using Contabilidade.Domain.Budgets;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class BudgetTemplateRepository(AppDbContext db) : IBudgetTemplateRepository
{
    public Task<List<BudgetTemplateItem>> ListAsync(Guid userId, CancellationToken ct) =>
        db.BudgetTemplateItems.AsNoTracking().Where(i => i.UserId == userId).ToListAsync(ct);

    public Task<List<BudgetTemplateItem>> ListForUpdateAsync(Guid userId, CancellationToken ct) =>
        db.BudgetTemplateItems.Where(i => i.UserId == userId).ToListAsync(ct);

    public Task<BudgetTemplateItem?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.BudgetTemplateItems.FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, ct);

    // Subcategoria nula não entra no índice único do SQLite: a regra é checada aqui.
    public Task<bool> ExistsAsync(Guid userId, Guid categoryId, Guid? subcategoryId, CancellationToken ct) =>
        db.BudgetTemplateItems.AnyAsync(i => i.UserId == userId && i.CategoryId == categoryId
            && i.SubcategoryId == subcategoryId, ct);

    public async Task AddAsync(BudgetTemplateItem item, CancellationToken ct) => await db.BudgetTemplateItems.AddAsync(item, ct);
    public void Remove(BudgetTemplateItem item) => db.BudgetTemplateItems.Remove(item);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
