using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Categories;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Categories;

public sealed record SubcategoryDto(Guid Id, Guid CategoryId, string Name, string Color, string Icon, bool IsSystem);

public sealed record CategoryDto(
    Guid Id, string Name, string Type, string Color, string Icon, bool IsSystem, IReadOnlyList<SubcategoryDto> Subcategories,
    string? Priority = null);

public sealed record SaveCategoryCommand(string Name, string Type, string? Color, string? Icon, string? Priority = null);
public sealed record SaveSubcategoryCommand(string Name, string? Color, string? Icon);

internal static class CategoryMapper
{
    public static SubcategoryDto ToDto(Subcategory s) => new(s.Id, s.CategoryId, s.Name, s.Color, s.Icon, s.IsSystem);

    public static CategoryDto ToDto(Category c, IEnumerable<Subcategory> subs) =>
        new(c.Id, c.Name, c.Type.ToString(), c.Color, c.Icon, c.IsSystem,
            subs.OrderBy(s => SortKey(s.Name), StringComparer.Ordinal).Select(ToDto).ToList(), c.Priority?.ToString());

    public static CategoryPriority? ParsePriority(string? priority) =>
        string.IsNullOrWhiteSpace(priority) ? null
        : Enum.TryParse<CategoryPriority>(priority, ignoreCase: true, out var p) && Enum.IsDefined(p) ? p
        : throw new DomainException("Prioridade deve ser essencial, importante ou supérflua.");

    public static CategoryType ParseType(string? type) =>
        Enum.TryParse<CategoryType>(type, ignoreCase: true, out var t) && Enum.IsDefined(t)
            ? t
            : throw new DomainException("Tipo deve ser despesa ou receita.");

    /// <summary>Ordem alfabética sem diferenciar maiúsculas e acentos (não depende da cultura do servidor).</summary>
    public static string SortKey(string name)
    {
        const string from = "áàâãäéèêëíìîïóòôõöúùûüç";
        const string to = "aaaaaeeeeiiiiooooouuuuc";
        return string.Create(name.Length, name, (span, src) =>
        {
            for (var i = 0; i < src.Length; i++)
            {
                var ch = char.ToLowerInvariant(src[i]);
                var idx = from.IndexOf(ch);
                span[i] = idx >= 0 ? to[idx] : ch;
            }
        });
    }
}

public sealed class ListCategories(ICategoryRepository categories, IUserRepository users)
{
    public async Task<IReadOnlyList<CategoryDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var cats = await categories.ListVisibleAsync(userId, ct);
        var subs = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).ToLookup(s => s.CategoryId);
        return cats
            .OrderBy(c => c.Type) // despesas antes de receitas, como no original
            .ThenBy(c => CategoryMapper.SortKey(c.Name), StringComparer.Ordinal)
            .Select(c => CategoryMapper.ToDto(c, subs[c.Id]))
            .ToList();
    }
}

public sealed class CreateCategory(ICategoryRepository categories, IUserRepository users, IClock clock)
{
    public async Task<CategoryDto> ExecuteAsync(Guid userId, SaveCategoryCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var type = CategoryMapper.ParseType(cmd.Type);
        var category = Category.Create(userId, cmd.Name, type, cmd.Color, cmd.Icon, clock.UtcNow, CategoryMapper.ParsePriority(cmd.Priority));
        if (await categories.CategoryNameTakenAsync(userId, category.Name, type, null, ct))
            throw new AlreadyExistsException("Já existe uma categoria sua com esse nome e tipo.");
        await categories.AddAsync(category, ct);
        await categories.SaveChangesAsync(ct);
        return CategoryMapper.ToDto(category, []);
    }
}

public sealed class UpdateCategory(ICategoryRepository categories, IUserRepository users)
{
    public async Task<CategoryDto> ExecuteAsync(Guid userId, Guid categoryId, SaveCategoryCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var category = await categories.GetCategoryAsync(categoryId, ct)
            ?? throw new NotFoundException("Categoria não encontrada.");
        category.Update(userId, cmd.Name, CategoryMapper.ParseType(cmd.Type), cmd.Color, cmd.Icon, CategoryMapper.ParsePriority(cmd.Priority));
        if (await categories.CategoryNameTakenAsync(userId, category.Name, category.Type, category.Id, ct))
            throw new AlreadyExistsException("Já existe uma categoria sua com esse nome e tipo.");
        await categories.SaveChangesAsync(ct);
        var subs = (await categories.ListSubcategoriesVisibleAsync(userId, ct)).Where(s => s.CategoryId == category.Id);
        return CategoryMapper.ToDto(category, subs);
    }
}

public sealed class DeleteCategory(ICategoryRepository categories, IUserRepository users)
{
    /// <summary>Remove a categoria e suas subcategorias; os lançamentos que a usavam ficam sem categoria.</summary>
    public async Task ExecuteAsync(Guid userId, Guid categoryId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var category = await categories.GetCategoryAsync(categoryId, ct)
            ?? throw new NotFoundException("Categoria não encontrada.");
        category.EnsureEditableBy(userId);
        categories.Remove(category);
        await categories.SaveChangesAsync(ct);
    }
}

public sealed class CreateSubcategory(ICategoryRepository categories, IUserRepository users, IClock clock)
{
    public async Task<SubcategoryDto> ExecuteAsync(Guid userId, Guid categoryId, SaveSubcategoryCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        // A categoria-pai precisa ser visível ao usuário: dele ou padrão do sistema.
        var parent = await categories.GetCategoryAsync(categoryId, ct);
        if (parent is null || (!parent.IsSystem && parent.UserId != userId))
            throw new NotFoundException("Categoria não encontrada.");

        var sub = Subcategory.Create(parent.Id, userId, cmd.Name, cmd.Color, cmd.Icon, clock.UtcNow);
        if (await categories.SubcategoryNameTakenAsync(userId, parent.Id, sub.Name, null, ct))
            throw new AlreadyExistsException("Já existe uma subcategoria com esse nome nesta categoria.");
        await categories.AddAsync(sub, ct);
        await categories.SaveChangesAsync(ct);
        return CategoryMapper.ToDto(sub);
    }
}

public sealed class UpdateSubcategory(ICategoryRepository categories, IUserRepository users)
{
    public async Task<SubcategoryDto> ExecuteAsync(Guid userId, Guid subcategoryId, SaveSubcategoryCommand cmd, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var sub = await categories.GetSubcategoryAsync(subcategoryId, ct)
            ?? throw new NotFoundException("Subcategoria não encontrada.");
        sub.Update(userId, cmd.Name, cmd.Color, cmd.Icon);
        if (await categories.SubcategoryNameTakenAsync(userId, sub.CategoryId, sub.Name, sub.Id, ct))
            throw new AlreadyExistsException("Já existe uma subcategoria com esse nome nesta categoria.");
        await categories.SaveChangesAsync(ct);
        return CategoryMapper.ToDto(sub);
    }
}

public sealed class DeleteSubcategory(ICategoryRepository categories, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid subcategoryId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var sub = await categories.GetSubcategoryAsync(subcategoryId, ct)
            ?? throw new NotFoundException("Subcategoria não encontrada.");
        sub.EnsureEditableBy(userId);
        categories.Remove(sub);
        await categories.SaveChangesAsync(ct);
    }
}
