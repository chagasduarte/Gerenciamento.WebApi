using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Categories;

/// <summary>
/// Subcategoria de uma categoria (tabela `subcategoria` do sistema antigo). O usuário pode criar subcategorias
/// também sob categorias padrão; elas pertencem a ele. Sem dono, é padrão do sistema (somente leitura).
/// </summary>
public sealed class Subcategory : Entity<Guid>, IAggregateRoot
{
    public Guid CategoryId { get; private set; }
    public Guid? UserId { get; private set; }
    public string Name { get; private set; } = default!;
    public string Color { get; private set; } = default!;
    public string Icon { get; private set; } = default!;
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public bool IsSystem => UserId is null;

    private Subcategory() { }

    public static Subcategory Create(Guid categoryId, Guid userId, string? name, string? color, string? icon, DateTime now)
    {
        var sub = new Subcategory { Id = Guid.NewGuid(), CategoryId = categoryId, UserId = userId, CreatedAt = now };
        sub.Apply(name, color, icon);
        return sub;
    }

    public void LinkLegacy(int legacyId) => LegacyId = legacyId;

    public void EnsureEditableBy(Guid userId) => CategoryRules.EnsureEditableBy(UserId, userId, "Subcategorias");

    public void Update(Guid userId, string? name, string? color, string? icon)
    {
        EnsureEditableBy(userId);
        Apply(name, color, icon);
    }

    private void Apply(string? name, string? color, string? icon)
    {
        Name = CategoryRules.Name(name, "subcategoria");
        Color = CategoryRules.Color(color);
        Icon = CategoryRules.Icon(icon);
    }
}
