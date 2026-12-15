using Contabilidade.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class CategoryRepository(AppDbContext db) : ICategoryRepository
{
    public Task<List<Category>> ListVisibleAsync(Guid userId, CancellationToken ct) =>
        db.Categories.Where(c => c.UserId == null || c.UserId == userId).ToListAsync(ct);

    public Task<List<Subcategory>> ListSubcategoriesVisibleAsync(Guid userId, CancellationToken ct) =>
        db.Subcategories.Where(s => s.UserId == null || s.UserId == userId).ToListAsync(ct);

    public Task<Category?> GetCategoryAsync(Guid id, CancellationToken ct) =>
        db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<Subcategory?> GetSubcategoryAsync(Guid id, CancellationToken ct) =>
        db.Subcategories.FirstOrDefaultAsync(s => s.Id == id, ct);

    // SQLite compara texto sem ignorar maiúsculas: a checagem de duplicidade é feita em memória.
    public async Task<bool> CategoryNameTakenAsync(Guid userId, string name, CategoryType type, Guid? exceptId, CancellationToken ct)
    {
        var names = await db.Categories
            .Where(c => c.UserId == userId && c.Type == type && c.Id != exceptId)
            .Select(c => c.Name).ToListAsync(ct);
        return names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<bool> SubcategoryNameTakenAsync(Guid userId, Guid categoryId, string name, Guid? exceptId, CancellationToken ct)
    {
        var names = await db.Subcategories
            .Where(s => s.UserId == userId && s.CategoryId == categoryId && s.Id != exceptId)
            .Select(s => s.Name).ToListAsync(ct);
        return names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }

    public async Task AddAsync(Category category, CancellationToken ct) => await db.Categories.AddAsync(category, ct);
    public async Task AddAsync(Subcategory subcategory, CancellationToken ct) => await db.Subcategories.AddAsync(subcategory, ct);
    public void Remove(Category category) => db.Categories.Remove(category);
    public void Remove(Subcategory subcategory) => db.Subcategories.Remove(subcategory);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
