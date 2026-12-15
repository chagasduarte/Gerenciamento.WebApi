using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Categories;

/// <summary>
/// Categoria de lançamentos (equivale à tabela `categoria` do sistema antigo). Sem dono (<see cref="UserId"/> nulo)
/// é uma categoria padrão do sistema: visível a todos e somente leitura.
/// </summary>
public sealed class Category : Entity<Guid>, IAggregateRoot
{
    public Guid? UserId { get; private set; }
    public string Name { get; private set; } = default!;
    public CategoryType Type { get; private set; }
    public string Color { get; private set; } = default!;
    public string Icon { get; private set; } = default!;
    /// <summary>Id no sistema antigo (`categoria.id`); permite reimportar sem duplicar.</summary>
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public bool IsSystem => UserId is null;

    private Category() { }

    public static Category Create(Guid userId, string? name, CategoryType type, string? color, string? icon, DateTime now)
    {
        var category = new Category { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        category.Apply(name, type, color, icon);
        return category;
    }

    public void LinkLegacy(int legacyId) => LegacyId = legacyId;

    public void EnsureEditableBy(Guid userId) => CategoryRules.EnsureEditableBy(UserId, userId, "Categorias");

    public void Update(Guid userId, string? name, CategoryType type, string? color, string? icon)
    {
        EnsureEditableBy(userId);
        Apply(name, type, color, icon);
    }

    private void Apply(string? name, CategoryType type, string? color, string? icon)
    {
        if (!Enum.IsDefined(type)) throw new DomainException("Tipo deve ser despesa ou receita.");
        Name = CategoryRules.Name(name, "categoria");
        Type = type;
        Color = CategoryRules.Color(color);
        Icon = CategoryRules.Icon(icon);
    }
}
