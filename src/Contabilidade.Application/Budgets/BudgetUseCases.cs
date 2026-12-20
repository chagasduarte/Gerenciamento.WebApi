using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Transactions;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Budgets;

public sealed record BudgetLineDto(Guid Id, Guid? SubcategoryId, string? Subcategory, decimal Amount);

/// <param name="Planned">Soma dos orçamentos da categoria no mês.</param>
/// <param name="Paid">Lançamentos pagos (ou recebidos) da categoria no mês.</param>
/// <param name="Pending">Lançamentos pendentes da categoria no mês.</param>
public sealed record BudgetCategoryDto(
    Guid CategoryId, string Name, decimal Planned, decimal Paid, decimal Pending, IReadOnlyList<BudgetLineDto> Lines);

public sealed record BudgetTotalsDto(decimal Planned, decimal Paid, decimal Pending);

public sealed record BudgetSummaryDto(int Year, int Month, string Type, BudgetTotalsDto Totals, IReadOnlyList<BudgetCategoryDto> Categories);

public sealed record CreateBudgetCommand(Guid CategoryId, Guid? SubcategoryId, decimal Amount, int Year, int Month);

internal static class BudgetRules
{
    public static DateOnly Month(int year, int month)
    {
        if (year is < 2000 or > 2100) throw new DomainException("Ano inválido.");
        if (month is < 1 or > 12) throw new DomainException("Mês inválido.");
        return new DateOnly(year, month, 1);
    }

    public static CategoryType ParseType(string? type) =>
        Enum.TryParse<CategoryType>(type, true, out var t) && Enum.IsDefined(t)
            ? t : throw new DomainException("Tipo deve ser despesa ou receita.");
}

/// <summary>Planejado x realizado por categoria no mês. O realizado vem dos lançamentos (cartão conta na fatura).</summary>
public sealed class GetBudgetSummary(
    IBudgetRepository budgets, ITransactionRepository transactions, ICategoryRepository categories, IUserRepository users)
{
    public async Task<BudgetSummaryDto> ExecuteAsync(Guid userId, int year, int month, string? type, CancellationToken ct)
    {
        var first = BudgetRules.Month(year, month);
        var kind = type is null ? CategoryType.Expense : BudgetRules.ParseType(type);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var planned = await budgets.ListMonthAsync(userId, first, kind, ct);
        var txType = kind == CategoryType.Income ? TransactionType.Income : TransactionType.Expense;
        var realized = (await transactions.ListMonthAsync(userId, year, month, ct))
            .Where(t => t.Type == txType && t.CategoryId != null).ToList();

        var catNames = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        var subNames = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(s => s.Id, s => s.Name);

        var ids = planned.Select(b => b.CategoryId).Concat(realized.Select(t => t.CategoryId!.Value)).Distinct();
        var rows = ids.Select(id =>
        {
            var lines = planned.Where(b => b.CategoryId == id)
                .Select(b => new BudgetLineDto(b.Id, b.SubcategoryId,
                    b.SubcategoryId is { } s && subNames.TryGetValue(s, out var sn) ? sn : null, b.Amount))
                .OrderBy(l => CategoryMapper.SortKey(l.Subcategory ?? ""), StringComparer.Ordinal)
                .ToList();
            var mine = realized.Where(t => t.CategoryId == id).ToList();
            return new BudgetCategoryDto(id, catNames.GetValueOrDefault(id, "Categoria"),
                lines.Sum(l => l.Amount),
                mine.Where(t => t.Status == TransactionStatus.Paid).Sum(t => t.Amount),
                mine.Where(t => t.Status == TransactionStatus.Pending).Sum(t => t.Amount), lines);
        }).OrderBy(r => CategoryMapper.SortKey(r.Name), StringComparer.Ordinal).ToList();

        var totals = new BudgetTotalsDto(rows.Sum(r => r.Planned), rows.Sum(r => r.Paid), rows.Sum(r => r.Pending));
        return new BudgetSummaryDto(year, month, kind.ToString(), totals, rows);
    }
}

public sealed class CreateBudget(
    IBudgetRepository budgets, ICategoryRepository categories, IUserRepository users, IClock clock)
{
    public async Task<BudgetLineDto> ExecuteAsync(Guid userId, CreateBudgetCommand cmd, CancellationToken ct)
    {
        var month = BudgetRules.Month(cmd.Year, cmd.Month);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var category = await categories.GetCategoryAsync(cmd.CategoryId, ct);
        if (category is null || (category.UserId is not null && category.UserId != userId))
            throw new DomainException("Categoria não encontrada.");

        string? subName = null;
        if (cmd.SubcategoryId is { } subId)
        {
            var sub = await categories.GetSubcategoryAsync(subId, ct);
            if (sub is null || sub.CategoryId != category.Id || (sub.UserId is not null && sub.UserId != userId))
                throw new DomainException("Subcategoria não encontrada.");
            subName = sub.Name;
        }

        if (await budgets.ExistsAsync(userId, month, category.Id, cmd.SubcategoryId, ct))
            throw new AlreadyExistsException("Já existe orçamento para esta categoria neste mês.");

        var budget = Budget.Create(userId, category.Id, cmd.SubcategoryId, category.Type, cmd.Amount, month, null, clock.UtcNow);
        await budgets.AddAsync(budget, ct);
        await budgets.SaveChangesAsync(ct);
        return new BudgetLineDto(budget.Id, budget.SubcategoryId, subName, budget.Amount);
    }
}

/// <param name="Copied">Linhas criadas no mês de destino.</param>
/// <param name="Skipped">Linhas do mês anterior que já existiam no destino (não são sobrescritas).</param>
public sealed record CopyBudgetsResult(int Copied, int Skipped);

/// <summary>Copia os orçamentos (despesas e receitas) do mês anterior para o mês informado, sem sobrescrever o que já existe.</summary>
public sealed class CopyPreviousMonthBudgets(IBudgetRepository budgets, IUserRepository users, IClock clock)
{
    public async Task<CopyBudgetsResult> ExecuteAsync(Guid userId, int year, int month, CancellationToken ct)
    {
        var target = BudgetRules.Month(year, month);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var source = await budgets.ListMonthAllAsync(userId, target.AddMonths(-1), ct);
        var existing = (await budgets.ListMonthAllAsync(userId, target, ct))
            .Select(b => (b.CategoryId, b.SubcategoryId)).ToHashSet();

        int copied = 0, skipped = 0;
        foreach (var b in source)
        {
            if (!existing.Add((b.CategoryId, b.SubcategoryId))) { skipped++; continue; }
            await budgets.AddAsync(Budget.Create(userId, b.CategoryId, b.SubcategoryId, b.Type, b.Amount, target, null, clock.UtcNow), ct);
            copied++;
        }
        if (copied > 0) await budgets.SaveChangesAsync(ct);
        return new CopyBudgetsResult(copied, skipped);
    }
}

public sealed class UpdateBudget(IBudgetRepository budgets, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, decimal amount, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var budget = await budgets.GetAsync(id, userId, ct) ?? throw new NotFoundException("Planejamento não encontrado.");
        budget.UpdateAmount(amount);
        await budgets.SaveChangesAsync(ct);
    }
}

public sealed class DeleteBudget(IBudgetRepository budgets, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var budget = await budgets.GetAsync(id, userId, ct) ?? throw new NotFoundException("Planejamento não encontrado.");
        budgets.Remove(budget);
        await budgets.SaveChangesAsync(ct);
    }
}
