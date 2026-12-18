using System.Text;
using System.Text.Json;
using Contabilidade.Application.Ai;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Imports;

public sealed record CategorizeItem(string Description, string Type);
public sealed record CategorizedItem(string Description, string Type, Guid? CategoryId, string? CategoryName);

/// <summary>
/// Pede à IA a categoria das descrições que o histórico e as palavras-chave não resolveram. Só roda com IA local
/// (as descrições do extrato são dados financeiros) e só aceita categorias que o usuário realmente tem.
/// </summary>
public sealed class CategorizeStatementItems(ICategoryRepository categories, IUserRepository users, IAiChat chat)
{
    public const int MaxItems = 25;

    public async Task<IReadOnlyList<CategorizedItem>> ExecuteAsync(Guid userId, IReadOnlyList<CategorizeItem>? items, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        if (items is null || items.Count == 0) return [];
        if (items.Count > MaxItems) throw new AiException($"Envie no máximo {MaxItems} descrições por vez.", 400, "LOTE_GRANDE");
        if (!chat.KeepsDataLocal)
            throw new AiException("A categorização automática só funciona com a IA instalada no seu servidor.", 503, "IA_LOCAL_INDISPONIVEL");

        var visible = await categories.ListVisibleAsync(userId, ct);
        var byType = new Dictionary<bool, Dictionary<string, Category>>
        {
            [false] = Pool(visible, CategoryType.Expense),
            [true] = Pool(visible, CategoryType.Income),
        };

        var prompt = new StringBuilder();
        prompt.AppendLine("Classifique cada lançamento do extrato bancário em UMA categoria da lista do seu tipo.");
        prompt.AppendLine($"Categorias de saída: {Names(byType[false])}.");
        prompt.AppendLine($"Categorias de entrada: {Names(byType[true])}.");
        prompt.AppendLine("Se nenhuma servir com segurança, use \"Sem categoria\". Transferência para pessoa física é \"Sem categoria\".");
        prompt.AppendLine("""Responda só JSON: {"itens":[{"n":1,"categoria":"Nome"}]} com um item por lançamento, na mesma numeração.""");
        prompt.AppendLine("Exemplos: \"COMPRA DÉBITO ATACADAO\" (saída) -> Alimentação; \"PAGAMENTO DE SEGURO\" (saída) -> Sem categoria se não houver categoria de seguro.");
        prompt.AppendLine();
        for (var i = 0; i < items.Count; i++)
        {
            var income = IsIncome(items[i].Type);
            prompt.AppendLine($"{i + 1}. [{(income ? "entrada" : "saída")}] {Trim(items[i].Description)}");
        }

        var json = await chat.CompleteJsonAsync([new("system", "Você classifica lançamentos de extrato bancário brasileiro. Responda apenas JSON."), new("user", prompt.ToString())], false, ct);
        var picks = Parse(json, items.Count);

        var result = new List<CategorizedItem>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            Category? cat = null;
            if (picks.TryGetValue(i + 1, out var name) && !string.IsNullOrWhiteSpace(name))
                byType[IsIncome(items[i].Type)].TryGetValue(CategoryMapper.SortKey(name).Trim(), out cat);
            result.Add(new(items[i].Description, items[i].Type, cat?.Id, cat?.Name));
        }
        return result;
    }

    private static bool IsIncome(string type) => type.Equals("Income", StringComparison.OrdinalIgnoreCase);
    private static string Trim(string s) => s.Length > 120 ? s[..120] : s;

    private static Dictionary<string, Category> Pool(IEnumerable<Category> all, CategoryType type) =>
        all.Where(c => c.Type == type).GroupBy(c => CategoryMapper.SortKey(c.Name).Trim()).ToDictionary(g => g.Key, g => g.First());

    private static string Names(Dictionary<string, Category> pool) =>
        pool.Count == 0 ? "(nenhuma)" : string.Join(", ", pool.Values.Select(c => c.Name));

    private static Dictionary<int, string> Parse(string json, int count)
    {
        var picks = new Dictionary<int, string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("itens", out var list) || list.ValueKind != JsonValueKind.Array)
                throw new AiException("A IA não devolveu categorias neste lote.", 422, "IA_SEM_RESULTADO");
            foreach (var e in list.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("n", out var n) || !n.TryGetInt32(out var index) || index < 1 || index > count) continue;
                if (e.TryGetProperty("categoria", out var c) && c.ValueKind == JsonValueKind.String) picks[index] = c.GetString()!;
            }
        }
        catch (JsonException) { throw new AiException("A IA não devolveu categorias neste lote.", 422, "IA_SEM_RESULTADO"); }
        return picks;
    }
}
