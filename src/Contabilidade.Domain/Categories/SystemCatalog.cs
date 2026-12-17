namespace Contabilidade.Domain.Categories;

public sealed record SystemCategory(int LegacyId, string Name, string Icon, CategoryType Type, CategoryPriority? Priority = null);
public sealed record SystemSubcategory(int LegacyId, int CategoryLegacyId, string Name, string Icon);

/// <summary>
/// Categorias e subcategorias padrão do sistema, as mesmas do sistema antigo (linhas sem dono). Têm ids fixos
/// para que o banco possa semeá-las e a importação reconheça as referências dos lançamentos antigos.
/// </summary>
public static class SystemCatalog
{
    public const string Color = "#3880ff";

    public static Guid CategoryId(int legacyId) => new($"00000000-0000-0000-0001-{legacyId:D12}");
    public static Guid SubcategoryId(int legacyId) => new($"00000000-0000-0000-0002-{legacyId:D12}");

    public static readonly DateTime SeededAt = new(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);

    public static IReadOnlyList<SystemCategory> Categories { get; } =
    [
        new(1, "Alimentação", "restaurant-outline", CategoryType.Expense, CategoryPriority.Essential),
        new(2, "Moradia", "home-outline", CategoryType.Expense, CategoryPriority.Essential),
        new(3, "Transporte", "car-outline", CategoryType.Expense, CategoryPriority.Essential),
        new(4, "Saúde", "medkit-outline", CategoryType.Expense, CategoryPriority.Essential),
        new(5, "Educação", "school-outline", CategoryType.Expense, CategoryPriority.Important),
        new(6, "Lazer", "game-controller-outline", CategoryType.Expense, CategoryPriority.Superfluous),
        new(7, "Salário", "cash-outline", CategoryType.Expense),
        new(8, "Investimentos", "trending-up-outline", CategoryType.Expense, CategoryPriority.Important),
        new(9, "Outros", "ellipsis-horizontal-outline", CategoryType.Expense, CategoryPriority.Important),
        new(10, "salario", "pricetag-outline", CategoryType.Expense),
    ];

    public static IReadOnlyList<SystemSubcategory> Subcategories { get; } =
    [
        new(1, 8, "Renda Fixa / Ações", "bar-chart-outline"),
        new(2, 1, "Restaurante / Delivery", "fast-food-outline"),
        new(3, 5, "Cursos & Livros", "book-outline"),
        new(4, 2, "Energia Elétrica", "flash-outline"),
        new(5, 4, "Consultas / Exames", "fitness-outline"),
        new(6, 6, "Viagens & Cinema", "film-outline"),
        new(7, 2, "Internet & TV", "wifi-outline"),
        new(8, 1, "Supermercado", "cart-outline"),
        new(9, 2, "Aluguel / Condomínio", "key-outline"),
        new(10, 3, "Combustível", "speedometer-outline"),
        new(11, 4, "Farmácia", "bandage-outline"),
        new(12, 2, "Água & Saneamento", "water-outline"),
        new(13, 7, "Salário Mensal", "wallet-outline"),
        new(14, 3, "Transporte Público / App", "bus-outline"),
    ];
}
