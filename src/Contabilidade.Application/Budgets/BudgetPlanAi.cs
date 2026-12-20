using System.Globalization;
using System.Text;
using System.Text.Json;
using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Ai;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Budgets;

public sealed record SuggestedBudgetLine(Guid CategoryId, string Name, decimal Percent, decimal Amount);

/// <param name="Unallocated">Parte da renda que a sugestão deixou sem categoria (folga).</param>
public sealed record BudgetPlanSuggestion(
    decimal Income, decimal Total, decimal Unallocated, string Summary, IReadOnlyList<SuggestedBudgetLine> Lines);

public sealed record TemplateLineCommand(Guid CategoryId, decimal Amount);

/// <summary>
/// Pede à IA um orçamento ideal para a renda informada (regra 50/30/20, reserva de emergência etc.).
/// A IA só recebe a renda e os nomes das categorias de despesa: nenhum lançamento do usuário.
/// Ela devolve PERCENTUAIS; os valores são calculados aqui (modelos pequenos erram conta) e nada é gravado.
/// </summary>
public sealed class SuggestBudgetPlan(IUserRepository users, ICategoryRepository categories, IAiChat chat)
{
    public const decimal MaxIncome = 10_000_000m;

    public async Task<BudgetPlanSuggestion> ExecuteAsync(Guid userId, decimal income, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        if (income <= 0 || income > MaxIncome) throw new DomainException("Informe a renda líquida mensal (maior que zero).");
        income = decimal.Round(income, 2);

        // "Salário" existe no catálogo como categoria de despesa por herança do sistema antigo: não é um gasto.
        var options = (await categories.ListVisibleAsync(userId, ct))
            .Where(c => c.Type == CategoryType.Expense && !Normalize(c.Name).StartsWith("salario"))
            .OrderBy(c => CategoryMapper.SortKey(c.Name), StringComparer.Ordinal).ToList();
        if (options.Count == 0) throw new DomainException("Cadastre categorias de despesa antes de gerar o planejamento.");

        var messages = new List<ChatMessage> { new("system", SystemPrompt), new("user", UserPrompt(income, options)) };

        var first = await chat.CompleteJsonAsync(messages, false, ct);
        if (PlanParser.TryParse(first, options, income, out var plan)) return plan!;

        messages.Add(new("assistant", first));
        messages.Add(new("user", "Seu JSON está inválido. Retorne NOVAMENTE apenas JSON no formato {\"categorias\":[{\"nome\":\"...\",\"percentual\":10}],\"resumo\":\"...\"}, usando somente nomes da lista."));
        var second = await chat.CompleteJsonAsync(messages, false, ct);
        if (PlanParser.TryParse(second, options, income, out plan)) return plan!;

        throw new AiException("Não consegui montar um planejamento agora. Tente novamente em instantes.", 422, "IA_SEM_RESULTADO");
    }

    internal static string Normalize(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString().Trim();
    }

    private static string PriorityLabel(CategoryPriority? p) => p switch
    {
        CategoryPriority.Essential => "essencial",
        CategoryPriority.Important => "importante",
        CategoryPriority.Superfluous => "supérflua",
        _ => "sem prioridade definida",
    };

    private static string UserPrompt(decimal income, IReadOnlyList<Category> options) =>
        $"Renda líquida mensal: R$ {income.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}\nCategorias de despesa disponíveis:\n"
        + string.Join("\n", options.Select(c => $"- {c.Name} ({PriorityLabel(c.Priority)})"));

    private const string SystemPrompt = """
        Você é um planejador financeiro pessoal. Monte o orçamento mensal ideal de uma pessoa no Brasil, distribuindo a renda líquida
        entre as categorias de despesa fornecidas, seguindo as melhores práticas de finanças pessoais:
        - Regra 50/30/20: cerca de 50% para necessidades (categorias essenciais), 30% para desejos (supérfluas e importantes) e 20% para o futuro
          (investimentos, reserva de emergência e quitação de dívidas).
        - Referências por categoria: moradia até ~30% da renda; transporte até ~15%; alimentação ~10-15%; saúde ~5-10%; educação conforme a necessidade.
        - Monte primeiro a reserva de emergência (3 a 6 meses de despesas) e invista com constância: se houver categoria de investimentos, reserve de 10% a 20%.
        - Limite os gastos supérfluos; nem toda categoria precisa receber valor.
        - A soma dos percentuais deve ficar entre 90 e 100.
        Responda ESTRITAMENTE em JSON, sem markdown, neste formato:
        {"categorias":[{"nome":"<nome exato de uma categoria da lista>","percentual":<número>}],"resumo":"<2 ou 3 frases em português explicando a lógica>"}
        Use SOMENTE nomes que estejam na lista. Os percentuais são números (por exemplo 12.5), não textos.
        """;
}

/// <summary>Valida e converte a resposta da IA em linhas do orçamento (casando os nomes com as categorias do usuário).</summary>
internal static class PlanParser
{
    public static bool TryParse(string json, IReadOnlyList<Category> options, decimal income, out BudgetPlanSuggestion? result)
    {
        result = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("categorias", out var arr) || arr.ValueKind != JsonValueKind.Array) return false;

            var byName = options.GroupBy(c => SuggestBudgetPlan.Normalize(c.Name)).ToDictionary(g => g.Key, g => g.First());
            var percents = new Dictionary<Guid, decimal>();
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("nome", out var n) || n.ValueKind != JsonValueKind.String
                    || !item.TryGetProperty("percentual", out var p) || p.ValueKind != JsonValueKind.Number
                    || !p.TryGetDecimal(out var pct)) continue;
                if (pct is <= 0 or > 100) continue;
                if (!byName.TryGetValue(SuggestBudgetPlan.Normalize(n.GetString() ?? ""), out var cat)) continue; // nome fora da lista
                percents[cat.Id] = percents.GetValueOrDefault(cat.Id) + pct;
            }
            if (percents.Count == 0) return false;

            // Soma acima de 100%: reduz proporcionalmente (a IA pode errar a conta).
            var sum = percents.Values.Sum();
            var factor = sum > 100m ? 100m / sum : 1m;

            var lines = percents
                .Select(kv =>
                {
                    var cat = options.First(c => c.Id == kv.Key);
                    // Arredonda para baixo: a soma dos valores nunca passa da renda.
                    var amount = decimal.Round(income * kv.Value * factor / 100m, 2, MidpointRounding.ToZero);
                    return (cat, amount);
                })
                .Where(x => x.amount > 0)
                .OrderByDescending(x => x.amount)
                .Select(x => new SuggestedBudgetLine(x.cat.Id, x.cat.Name, decimal.Round(x.amount / income * 100m, 1), x.amount))
                .ToList();
            if (lines.Count == 0) return false;

            var total = lines.Sum(l => l.Amount);
            var summary = root.TryGetProperty("resumo", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString()!.Trim() : "";
            if (summary.Length > 600) summary = summary[..600];
            result = new BudgetPlanSuggestion(income, total, income - total, summary, lines);
            return true;
        }
        catch (JsonException) { return false; }
    }
}

/// <summary>Substitui as linhas de DESPESA do padrão (as de receita ficam como estão).</summary>
public sealed class ReplaceExpenseTemplate(
    IBudgetTemplateRepository template, ICategoryRepository categories, IUserRepository users, IClock clock)
{
    public async Task<SaveTemplateResult> ExecuteAsync(Guid userId, IReadOnlyList<TemplateLineCommand> lines, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        if (lines.Count == 0) throw new DomainException("Inclua ao menos uma categoria no planejamento.");
        if (lines.Select(l => l.CategoryId).Distinct().Count() != lines.Count)
            throw new DomainException("Há categorias repetidas no planejamento.");

        var items = new List<BudgetTemplateItem>();
        foreach (var l in lines)
        {
            var (category, _) = await BudgetRules.ResolveLineAsync(categories, userId, l.CategoryId, null, ct);
            if (category.Type != CategoryType.Expense) throw new DomainException("Só categorias de despesa podem entrar nesta sugestão.");
            items.Add(BudgetTemplateItem.Create(userId, category.Id, null, category.Type, l.Amount, clock.UtcNow));
        }

        foreach (var old in (await template.ListForUpdateAsync(userId, ct)).Where(i => i.Type == CategoryType.Expense))
            template.Remove(old);
        foreach (var i in items) await template.AddAsync(i, ct);
        await template.SaveChangesAsync(ct);
        return new SaveTemplateResult(items.Count);
    }
}
