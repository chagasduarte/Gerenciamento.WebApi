namespace Contabilidade.Domain.Categories;

public interface ICategoryRepository
{
    /// <summary>Categorias do usuário mais as padrão do sistema.</summary>
    Task<List<Category>> ListVisibleAsync(Guid userId, CancellationToken ct);
    Task<List<Subcategory>> ListSubcategoriesVisibleAsync(Guid userId, CancellationToken ct);
    /// <summary>Busca qualquer categoria (inclusive de outro dono) para decidir entre 403 e 404.</summary>
    Task<Category?> GetCategoryAsync(Guid id, CancellationToken ct);
    Task<Subcategory?> GetSubcategoryAsync(Guid id, CancellationToken ct);
    Task<bool> CategoryNameTakenAsync(Guid userId, string name, CategoryType type, Guid? exceptId, CancellationToken ct);
    Task<bool> SubcategoryNameTakenAsync(Guid userId, Guid categoryId, string name, Guid? exceptId, CancellationToken ct);
    Task AddAsync(Category category, CancellationToken ct);
    Task AddAsync(Subcategory subcategory, CancellationToken ct);
    void Remove(Category category);
    void Remove(Subcategory subcategory);
    Task SaveChangesAsync(CancellationToken ct);
}
