using Contabilidade.Application.Common;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Reports;

/// <param name="Date">Data efetiva: compras no cartão contam na data de pagamento da fatura.</param>
public sealed record ReportItemDto(
    Guid Id, string Type, string Description, decimal Amount, DateOnly Date, string Status, bool IsCard,
    Guid? CategoryId, string? Category, string? Subcategory);

/// <summary>Lançamentos de um intervalo de datas, a base do relatório (os agrupamentos e gráficos são montados na tela).</summary>
public sealed class GetReportTransactions(
    ITransactionRepository transactions, ICategoryRepository categories, IUserRepository users)
{
    /// <summary>Intervalo máximo aceito (evita consultas gigantes).</summary>
    public const int MaxDays = 366 * 5;

    public async Task<IReadOnlyList<ReportItemDto>> ExecuteAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from > to) throw new DomainException("A data inicial precisa ser anterior à final.");
        if (to.DayNumber - from.DayNumber + 1 > MaxDays) throw new DomainException("Escolha um período de até 5 anos.");
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var list = await transactions.ListRangeAsync(userId, from, to, ct);
        var categoryNames = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        var subNames = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(s => s.Id, s => s.Name);

        return list
            .OrderByDescending(t => t.EffectiveDate).ThenByDescending(t => t.CreatedAt)
            .Select(t => new ReportItemDto(
                t.Id, t.Type.ToString(), t.Description, t.Amount, t.EffectiveDate, t.Status.ToString(), t.CardId is not null,
                t.CategoryId,
                t.CategoryId is { } c && categoryNames.TryGetValue(c, out var cn) ? cn : null,
                t.SubcategoryId is { } s && subNames.TryGetValue(s, out var sn) ? sn : null))
            .ToList();
    }
}
