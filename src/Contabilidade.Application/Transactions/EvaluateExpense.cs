using System.Globalization;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Transactions;

public sealed record AdviceFact(string Label, string Value);

/// <param name="Verdict">"ok" (dentro do esperado), "attention" (atenção), "avoid" (evite) ou "unknown" (faltam dados).</param>
public sealed record ExpenseAdviceDto(string Verdict, string Title, string Message, IReadOnlyList<AdviceFact> Facts, string? Hint);

/// <summary>
/// Parecer sobre uma despesa já lançada: ela cabe no mês? É prioritária? Tudo calculado em código a partir dos
/// dados do usuário (renda do mês, orçamento da categoria, prioridade), sem depender de IA para os números.
/// </summary>
public sealed class EvaluateExpense(
    ITransactionRepository transactions, ICategoryRepository categories, IBudgetRepository budgets, IUserRepository users,
    IAccountRepository accounts)
{
    private static readonly CultureInfo Br = new("pt-BR");

    /// <summary>Teto de referência por categoria (fatia da renda); sem correspondência, vale o da prioridade.</summary>
    private static readonly (string Key, decimal Cap)[] NameCaps =
    [
        ("aliment", 0.20m), ("mercado", 0.20m), ("morad", 0.30m), ("transporte", 0.15m),
        ("saude", 0.15m), ("educa", 0.10m), ("lazer", 0.08m),
    ];

    public async Task<ExpenseAdviceDto> ExecuteAsync(Guid userId, Guid transactionId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var tx = await transactions.GetAsync(transactionId, userId, ct)
            ?? throw new NotFoundException("Lançamento não encontrado.");
        if (tx.Type != TransactionType.Expense)
            throw new DomainException("O parecer vale só para despesas.");

        var month = await transactions.ListMonthAsync(userId, tx.Date.Year, tx.Date.Month, ct);
        var income = month.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount);
        if (income <= 0) income = await AverageIncomeAsync(userId, tx.Date, ct);
        var expenses = month.Where(t => t.Type == TransactionType.Expense).Sum(t => t.Amount);

        Category? category = null;
        if (tx.CategoryId is { } cid) category = await categories.GetCategoryAsync(cid, ct);
        var inCategory = category is null ? 0m
            : month.Where(t => t.Type == TransactionType.Expense && t.CategoryId == category.Id).Sum(t => t.Amount);
        var planned = category is null ? 0m
            : (await budgets.ListMonthAsync(userId, new DateOnly(tx.Date.Year, tx.Date.Month, 1), CategoryType.Expense, ct))
                .Where(b => b.CategoryId == category.Id).Sum(b => b.Amount);

        if (income <= 0)
            return new("unknown", "Faltam dados para avaliar",
                "Não encontrei receitas neste mês (nem nos três anteriores). Cadastre sua renda para eu avaliar se o gasto cabe no seu orçamento.",
                [new("Gasto", Money(tx.Amount))], null);

        var reserve = (await accounts.ListAsync(userId, ct)).Sum(a => a.Balance);
        var thinReserve = reserve < expenses; // guardado em contas não cobre nem 1 mês de despesas
        var priority = category?.Priority ?? CategoryPriority.Important;
        var leftover = income - expenses;
        var share = inCategory / income;
        var cap = CapFor(category, priority);
        var overBudget = planned > 0 && inCategory > planned;
        var nearBudget = planned > 0 && inCategory >= planned * 0.9m;
        var name = category?.Name ?? "sem categoria";

        var facts = new List<AdviceFact>
        {
            new("Gasto", Money(tx.Amount)),
            new("Renda do mês", Money(income)),
            new("Sobra do mês", Money(leftover)),
        };
        if (reserve != 0) facts.Add(new("Guardado em contas", $"{Money(reserve)} ({(expenses > 0 ? (reserve / expenses).ToString("0.#", Br) : "—")} mês(es) de despesas)"));
        if (category is not null)
        {
            facts.Add(new($"Total em {name}", $"{Money(inCategory)} ({Pct(share)} da renda; referência até {Pct(cap)})"));
            if (planned > 0) facts.Add(new("Orçamento da categoria", $"{Money(inCategory)} de {Money(planned)}"));
        }

        string? hint = category is null ? "Escolha uma categoria para eu avaliar melhor."
            : category.Priority is null ? $"Defina a prioridade da categoria {name} (essencial, importante ou supérflua) para um parecer mais preciso." : null;

        string verdict, title, message;
        if (priority == CategoryPriority.Superfluous)
        {
            if (leftover < 0 || overBudget)
            {
                verdict = "avoid"; title = "Evite este gasto";
                message = leftover < 0
                    ? $"{tx.Description} não é prioritário e seu mês já está no negativo ({Money(-leftover)} acima da renda). Evite gastos assim agora."
                    : $"{tx.Description} não é prioritário e o orçamento de {name} já foi ultrapassado ({Money(inCategory)} de {Money(planned)}).";
            }
            else if (leftover < income * 0.10m || nearBudget || share > cap)
            {
                verdict = "attention"; title = "Atenção com gastos não prioritários";
                message = $"{tx.Description} é um gasto não prioritário e o orçamento está apertado: sobram {Money(leftover)} no mês ({Pct(Math.Max(leftover, 0) / income)} da renda). Considere adiar.{(thinReserve ? " Além disso, o que você tem guardado em contas não cobre um mês de despesas." : "")}";
            }
            else
            {
                verdict = "ok"; title = "Cabe no orçamento";
                message = $"{tx.Description} não é prioritário, mas cabe: após ele sobram {Money(leftover)} no mês e {name} está em {Pct(share)} da renda.";
            }
        }
        else
        {
            var essential = priority == CategoryPriority.Essential;
            if (share > cap)
            {
                verdict = "attention"; title = $"{name} acima da referência";
                message = $"Você já gastou {Pct(share)} da renda em {name} neste mês, acima da referência de {Pct(cap)}. Vale revisar onde dá para reduzir.";
            }
            else if (overBudget)
            {
                verdict = "attention"; title = "Orçamento da categoria estourado";
                message = $"O orçamento de {name} foi ultrapassado ({Money(inCategory)} de {Money(planned)}). {(essential ? "É um gasto necessário, mas" : "")} reveja as próximas compras da categoria.".Trim();
            }
            else if (leftover < 0)
            {
                verdict = "attention"; title = "Mês no negativo";
                message = $"{(essential ? "É um gasto necessário" : "O gasto é importante")}, mas o mês fecha {Money(-leftover)} acima da renda. Revise os gastos não prioritários.";
            }
            else
            {
                verdict = "ok"; title = essential ? "Gasto essencial dentro do esperado" : "Dentro do esperado";
                message = $"Você fez certo: {name} soma {Pct(share)} da renda neste mês (referência até {Pct(cap)}) e ainda sobram {Money(leftover)}.";
            }
        }
        return new(verdict, title, message, facts, hint);
    }

    private async Task<decimal> AverageIncomeAsync(Guid userId, DateOnly date, CancellationToken ct)
    {
        var totals = new List<decimal>();
        for (var i = 1; i <= 3; i++)
        {
            var d = date.AddMonths(-i);
            var sum = (await transactions.ListMonthAsync(userId, d.Year, d.Month, ct))
                .Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount);
            if (sum > 0) totals.Add(sum);
        }
        return totals.Count == 0 ? 0 : totals.Average();
    }

    private static decimal CapFor(Category? category, CategoryPriority priority)
    {
        var key = category is null ? "" : CategoryMapper.SortKey(category.Name);
        foreach (var (k, cap) in NameCaps) if (key.Contains(k)) return cap;
        return priority switch { CategoryPriority.Essential => 0.25m, CategoryPriority.Important => 0.12m, _ => 0.06m };
    }

    private static string Money(decimal v) => v.ToString("C2", Br);
    private static string Pct(decimal v) => (v * 100).ToString("0.#", Br) + "%";
}
