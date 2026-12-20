using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Categories;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Budgets;

public sealed record BudgetTemplateCategoryDto(Guid CategoryId, string Name, decimal Planned, IReadOnlyList<BudgetLineDto> Lines);

public sealed record BudgetTemplateDto(string Type, decimal Total, IReadOnlyList<BudgetTemplateCategoryDto> Categories);

public sealed record SaveTemplateItemCommand(Guid CategoryId, Guid? SubcategoryId, decimal Amount);

/// <param name="Copied">Linhas criadas no mês.</param>
/// <param name="Skipped">Linhas do padrão que o mês já tinha (não são sobrescritas).</param>
public sealed record ApplyTemplateResult(int Copied, int Skipped);

/// <param name="Saved">Linhas que passaram a compor o padrão (0 = o mês não tinha orçamento e o padrão foi mantido).</param>
public sealed record SaveTemplateResult(int Saved);

/// <summary>O planejamento padrão do usuário, por tipo (despesas ou receitas).</summary>
public sealed class GetBudgetTemplate(
    IBudgetTemplateRepository template, ICategoryRepository categories, IUserRepository users)
{
    public async Task<BudgetTemplateDto> ExecuteAsync(Guid userId, string? type, CancellationToken ct)
    {
        var kind = type is null ? CategoryType.Expense : BudgetRules.ParseType(type);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var items = (await template.ListAsync(userId, ct)).Where(i => i.Type == kind).ToList();
        var catNames = (await categories.ListVisibleAsync(userId, ct)).ToDictionary(c => c.Id, c => c.Name);
        var subNames = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToDictionary(s => s.Id, s => s.Name);

        var rows = items.GroupBy(i => i.CategoryId).Select(g =>
        {
            var lines = g.Select(i => new BudgetLineDto(i.Id, i.SubcategoryId,
                    i.SubcategoryId is { } s && subNames.TryGetValue(s, out var sn) ? sn : null, i.Amount))
                .OrderBy(l => CategoryMapper.SortKey(l.Subcategory ?? ""), StringComparer.Ordinal).ToList();
            return new BudgetTemplateCategoryDto(g.Key, catNames.GetValueOrDefault(g.Key, "Categoria"), lines.Sum(l => l.Amount), lines);
        }).OrderBy(r => CategoryMapper.SortKey(r.Name), StringComparer.Ordinal).ToList();

        return new BudgetTemplateDto(kind.ToString(), rows.Sum(r => r.Planned), rows);
    }
}

public sealed class CreateTemplateItem(
    IBudgetTemplateRepository template, ICategoryRepository categories, IUserRepository users, IClock clock)
{
    public async Task<BudgetLineDto> ExecuteAsync(Guid userId, SaveTemplateItemCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var (category, subName) = await BudgetRules.ResolveLineAsync(categories, userId, cmd.CategoryId, cmd.SubcategoryId, ct);

        if (await template.ExistsAsync(userId, category.Id, cmd.SubcategoryId, ct))
            throw new AlreadyExistsException("Esta categoria já está no planejamento padrão.");

        var item = BudgetTemplateItem.Create(userId, category.Id, cmd.SubcategoryId, category.Type, cmd.Amount, clock.UtcNow);
        await template.AddAsync(item, ct);
        await template.SaveChangesAsync(ct);
        return new BudgetLineDto(item.Id, item.SubcategoryId, subName, item.Amount);
    }
}

public sealed class UpdateTemplateItem(IBudgetTemplateRepository template, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, decimal amount, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var item = await template.GetAsync(id, userId, ct) ?? throw new NotFoundException("Item do padrão não encontrado.");
        item.UpdateAmount(amount);
        await template.SaveChangesAsync(ct);
    }
}

public sealed class DeleteTemplateItem(IBudgetTemplateRepository template, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var item = await template.GetAsync(id, userId, ct) ?? throw new NotFoundException("Item do padrão não encontrado.");
        template.Remove(item);
        await template.SaveChangesAsync(ct);
    }
}

/// <summary>Cria no mês as linhas do padrão (despesas e receitas), sem sobrescrever o que o mês já tem.</summary>
public sealed class ApplyBudgetTemplate(
    IBudgetTemplateRepository template, IBudgetRepository budgets, IUserRepository users, IClock clock)
{
    public async Task<ApplyTemplateResult> ExecuteAsync(Guid userId, int year, int month, CancellationToken ct)
    {
        var target = BudgetRules.Month(year, month);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var items = await template.ListAsync(userId, ct);
        var existing = (await budgets.ListMonthAllAsync(userId, target, ct))
            .Select(b => (b.CategoryId, b.SubcategoryId)).ToHashSet();

        int copied = 0, skipped = 0;
        foreach (var i in items)
        {
            if (!existing.Add((i.CategoryId, i.SubcategoryId))) { skipped++; continue; }
            await budgets.AddAsync(Budget.Create(userId, i.CategoryId, i.SubcategoryId, i.Type, i.Amount, target, null, clock.UtcNow), ct);
            copied++;
        }
        if (copied > 0) await budgets.SaveChangesAsync(ct);
        return new ApplyTemplateResult(copied, skipped);
    }
}

/// <summary>
/// Define o padrão a partir dos orçamentos de um mês (despesas e receitas), substituindo o padrão atual.
/// Um mês sem orçamento não faz nada: o padrão existente nunca é esvaziado por engano.
/// </summary>
public sealed class SaveMonthAsBudgetTemplate(
    IBudgetTemplateRepository template, IBudgetRepository budgets, IUserRepository users, IClock clock)
{
    public async Task<SaveTemplateResult> ExecuteAsync(Guid userId, int year, int month, CancellationToken ct)
    {
        var source = BudgetRules.Month(year, month);
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);

        var lines = await budgets.ListMonthAllAsync(userId, source, ct);
        if (lines.Count == 0) return new SaveTemplateResult(0);

        foreach (var old in await TrackedAsync(userId, ct)) template.Remove(old);
        foreach (var b in lines)
            await template.AddAsync(BudgetTemplateItem.Create(userId, b.CategoryId, b.SubcategoryId, b.Type, b.Amount, clock.UtcNow), ct);
        await template.SaveChangesAsync(ct);
        return new SaveTemplateResult(lines.Count);
    }

    private async Task<List<BudgetTemplateItem>> TrackedAsync(Guid userId, CancellationToken ct)
    {
        var ids = (await template.ListAsync(userId, ct)).Select(i => i.Id).ToList();
        var tracked = new List<BudgetTemplateItem>();
        foreach (var id in ids)
            if (await template.GetAsync(id, userId, ct) is { } item) tracked.Add(item);
        return tracked;
    }
}
