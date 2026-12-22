using Contabilidade.Application.Transactions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Dashboard;

public sealed record MonthProjectionDto(int Month, decimal Income, decimal Expense, decimal Balance, decimal Accumulated);

internal static class YearRule
{
    public static void Validate(int year)
    {
        if (year is < 2000 or > 2100) throw new DomainException("Ano inválido.");
    }
}

/// <summary>Entradas, saídas e saldo mês a mês de um ano. O acumulado (progressão) soma os meses do próprio ano, como no sistema original.</summary>
public sealed class GetYearProjection(ITransactionRepository transactions, IUserRepository users)
{
    public async Task<IReadOnlyList<MonthProjectionDto>> ExecuteAsync(Guid userId, int year, CancellationToken ct)
    {
        YearRule.Validate(year);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var all = await transactions.ListUntilAsync(userId, new DateOnly(year, 12, 31), ct);
        var accumulated = 0m;

        var months = new List<MonthProjectionDto>(12);
        for (var month = 1; month <= 12; month++)
        {
            var inMonth = all.Where(t => t.EffectiveDate.Year == year && t.EffectiveDate.Month == month).ToList();
            var income = inMonth.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount);
            var expense = inMonth.Where(t => t.Type == TransactionType.Expense).Sum(t => t.Amount);
            accumulated += income - expense;
            months.Add(new MonthProjectionDto(month, income, expense, income - expense, accumulated));
        }
        return months;
    }
}


public sealed record ExpenseItemDto(Guid Id, string Description, decimal Amount, DateOnly Date, string Status,
    string Origin, string OriginLabel, int? InstallmentNumber, int? InstallmentTotal, string? Category);

/// <param name="CurrentBalance">Saldo liquidado (pagos) até o fim do mês corrente.</param>
/// <param name="ProjectedBalance">Saldo atual + entradas pendentes − saídas pendentes do mês escolhido.</param>
/// <param name="AccountsBalance">Soma dos saldos das contas (corrente, poupança, carteira) informados pelo usuário; podem ser negativos.</param>
/// <param name="PreviousSurplus">Soma das sobras (entradas − saídas, pagas ou não, cartão incluído) de todos os meses anteriores ao escolhido, de todos os anos.</param>
public sealed record MonthSummaryDto(
    decimal CurrentBalance, decimal MonthIncome, decimal PendingIncome,
    decimal MonthExpenses, decimal PendingExpenses, decimal ProjectedBalance,
    IReadOnlyList<ExpenseItemDto> Expenses, decimal PreviousSurplus = 0, decimal AccountsBalance = 0);

/// <summary>Resumo de um mês: receitas, despesas, pendências, saldo projetado e a lista de despesas.</summary>
public sealed class GetMonthSummary(
    ITransactionRepository transactions, IUserRepository users, ICategoryRepository categories, RecurrenceWindow recurrence,
    IAccountRepository accounts)
{
    public async Task<MonthSummaryDto> ExecuteAsync(Guid userId, int year, int month, DateOnly today, CancellationToken ct)
    {
        YearRule.Validate(year);
        if (month is < 1 or > 12) throw new DomainException("Mês inválido.");
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        await recurrence.EnsureAsync(userId, today, ct);

        var endOfCurrentMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        var until = new DateOnly(Math.Max(year, today.Year), 12, 31);
        var all = await transactions.ListUntilAsync(userId, until, ct);

        var currentBalance = all.Where(t => t.Status == TransactionStatus.Paid && (t.CardId is null ? t.EffectiveDate : t.Date) < endOfCurrentMonth)
            .Sum(t => t.SignedAmount);

        var inMonth = all.Where(t => t.EffectiveDate.Year == year && t.EffectiveDate.Month == month).ToList();
        decimal Sum(TransactionType type, TransactionStatus? status = null) => inMonth
            .Where(t => t.Type == type && (status is null || t.Status == status)).Sum(t => t.Amount);

        var income = Sum(TransactionType.Income);
        var pendingIncome = Sum(TransactionType.Income, TransactionStatus.Pending);
        var expenses = Sum(TransactionType.Expense);
        var pendingExpenses = Sum(TransactionType.Expense, TransactionStatus.Pending);

        // Rótulo como no original: subcategoria, senão categoria; sem nenhuma, a tela mostra "Geral".
        var categoryNames = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        var subcategoryNames = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        string? LabelOf(Transaction t) =>
            t.SubcategoryId is { } s && subcategoryNames.TryGetValue(s, out var sn) ? sn
            : t.CategoryId is { } c && categoryNames.TryGetValue(c, out var cn) ? cn
            : null;

        var items = inMonth.Where(t => t.Type == TransactionType.Expense)
            .OrderByDescending(t => t.CardId is null ? t.EffectiveDate : t.Date).ThenByDescending(t => t.CreatedAt)
            .Select(t => new ExpenseItemDto(t.Id, t.Description, t.Amount, t.CardId is null ? t.EffectiveDate : t.Date, t.Status.ToString(),
                t.CardId is null ? "Account" : "Card", t.CardId is null ? "Conta Corrente" : "Cartão",
                t.InstallmentNumber, t.InstallmentTotal, LabelOf(t)))
            .ToList();

        // Soma das sobras de todos os meses anteriores (de qualquer ano): tudo o que tem data efetiva antes do dia 1º do mês escolhido.
        var monthStart = new DateOnly(year, month, 1);
        var previousSurplus = all.Where(t => t.EffectiveDate < monthStart).Sum(t => t.SignedAmount);

        var accountsBalance = (await accounts.ListAsync(userId, ct)).Sum(a => a.Balance);

        return new MonthSummaryDto(currentBalance, income, pendingIncome, expenses, pendingExpenses,
            currentBalance + pendingIncome - pendingExpenses, items, previousSurplus, accountsBalance);
    }
}
