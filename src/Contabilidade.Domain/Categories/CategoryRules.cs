using System.Text.RegularExpressions;
using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Categories;

/// <summary>Regras compartilhadas por categoria e subcategoria.</summary>
internal static partial class CategoryRules
{
    public const string DefaultColor = "#3880ff";
    public const string DefaultIcon = "pricetag-outline";

    public static string Name(string? name, string what)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60)
            throw new DomainException($"Informe o nome da {what} (até 60 caracteres).");
        return name;
    }

    public static string Color(string? color)
    {
        if (string.IsNullOrWhiteSpace(color)) return DefaultColor;
        if (!HexColor().IsMatch(color)) throw new DomainException("Cor inválida. Use o formato #rrggbb.");
        return color.ToLowerInvariant();
    }

    public static string Icon(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon)) return DefaultIcon;
        if (icon.Length > 40 || !IconName().IsMatch(icon)) throw new DomainException("Ícone inválido.");
        return icon;
    }

    /// <summary>Itens padrão do sistema (sem dono) não podem ser alterados; itens de outro usuário nem existem para quem pede.</summary>
    public static void EnsureEditableBy(Guid? ownerId, Guid userId, string what)
    {
        if (ownerId is null) throw new ForbiddenException($"{what} padrão do sistema não podem ser alteradas.");
        if (ownerId != userId) throw new NotFoundException($"{what} não encontrada.");
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex HexColor();
    [GeneratedRegex("^[a-z0-9-]+$")] private static partial Regex IconName();
}
