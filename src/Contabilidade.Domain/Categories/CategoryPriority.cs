namespace Contabilidade.Domain.Categories;

/// <summary>Quão necessário é gastar na categoria; base do parecer sobre um gasto novo.</summary>
public enum CategoryPriority
{
    /// <summary>Contas e necessidades básicas (moradia, mercado, saúde).</summary>
    Essential = 0,
    /// <summary>Importante, mas com margem para ajustar.</summary>
    Important = 1,
    /// <summary>Não prioritário (lazer, roupas, compras por impulso).</summary>
    Superfluous = 2,
}
