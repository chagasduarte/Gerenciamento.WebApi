using Contabilidade.Application.Common;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Dashboard;

public sealed record MonthProjectionDto(int Month, decimal Income, decimal Expense, decimal Balance, decimal Accumulated);

public sealed record InstallmentPaymentDto(int Number, int Month, decimal Amount, bool Paid);

public sealed record InstallmentPlanDto(Guid GroupId, string Description, int TotalInstallments,
    IReadOnlyList<InstallmentPaymentDto> Payments);

internal static class YearRule
{
    public static void Validate(int year)
    {
        if (year is < 2000 or > 2100) throw new DomainException("Ano inválido.");
    }
}

/// <summary>Entradas, saídas e saldo mês a mês de um ano. O acumulado parte do saldo dos anos anteriores.</summary>
public sealed class GetYearProjection(ITransactionRepository transactions, IUserRepository users)
{
    public async Task<IReadOnlyList<MonthProjectionDto>> ExecuteAsync(Guid userId, int year, CancellationToken ct)
    {
        YearRule.Validate(year);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var all = await transactions.ListUntilAsync(userId, new DateOnly(year, 12, 31), ct);
        var start = new DateOnly(year, 1, 1);
        var accumulated = all.Where(t => t.EffectiveDate < start).Sum(t => t.SignedAmount);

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

/// <summary>Calendário de compras parceladas com parcelas no ano.</summary>
public sealed class GetInstallmentTimeline(ITransactionRepository transactions, IUserRepository users)
{
    private const string Suffix = " - Parcela";

    public async Task<IReadOnlyList<InstallmentPlanDto>> ExecuteAsync(Guid userId, int year, CancellationToken ct)
    {
        YearRule.Validate(year);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var all = await transactions.ListUntilAsync(userId, new DateOnly(year, 12, 31), ct);

        return all
            .Where(t => t.InstallmentGroupId is not null && t.EffectiveDate.Year == year)
            .GroupBy(t => t.InstallmentGroupId!.Value)
            .Select(g =>
            {
                var payments = g.OrderBy(t => t.EffectiveDate)
                    .Select(t => new InstallmentPaymentDto(
                        t.InstallmentNumber ?? 0, t.EffectiveDate.Month, t.Amount, t.Status == TransactionStatus.Paid))
                    .ToList();
                var first = g.First();
                var name = first.Description.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
                    ? first.Description[..^Suffix.Length]
                    : first.Description;
                return new InstallmentPlanDto(g.Key, name, first.InstallmentTotal ?? payments.Count, payments);
            })
            .OrderBy(p => p.Payments[0].Month)
            .ThenByDescending(p => p.Payments.Count)
            .ToList();
    }
}
