using Contabilidade.Domain.Budgets;
using Contabilidade.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class BudgetRepository(AppDbContext db) : IBudgetRepository
{
    public Task<List<Budget>> ListMonthAsync(Guid userId, DateOnly month, CategoryType type, CancellationToken ct) =>
        db.Budgets.AsNoTracking().Where(b => b.UserId == userId && b.Month == month && b.Type == type).ToListAsync(ct);

    public Task<List<Budget>> ListMonthAllAsync(Guid userId, DateOnly month, CancellationToken ct) =>
        db.Budgets.AsNoTracking().Where(b => b.UserId == userId && b.Month == month).ToListAsync(ct);

    public Task<Budget?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Budgets.FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId, ct);

    // O índice único não cobre subcategoria nula (SQLite trata nulos como distintos): a regra é checada aqui.
    public Task<bool> ExistsAsync(Guid userId, DateOnly month, Guid categoryId, Guid? subcategoryId, CancellationToken ct) =>
        db.Budgets.AnyAsync(b => b.UserId == userId && b.Month == month && b.CategoryId == categoryId
            && b.SubcategoryId == subcategoryId, ct);

    public async Task<Dictionary<int, Budget>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct) =>
        (await db.Budgets.Where(b => b.UserId == userId && b.LegacyId != null).ToListAsync(ct))
            .ToDictionary(b => b.LegacyId!.Value);

    public async Task AddAsync(Budget budget, CancellationToken ct) => await db.Budgets.AddAsync(budget, ct);
    public void Remove(Budget budget) => db.Budgets.Remove(budget);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
