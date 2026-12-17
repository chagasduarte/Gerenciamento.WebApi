using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Cards;

/// <summary>Cartão de crédito do usuário (equivale à tabela `cartoes` do sistema antigo).</summary>
public sealed class Card : Entity<Guid>, IAggregateRoot
{
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = default!;
    public decimal Limit { get; private set; }
    /// <summary>Dia do mês em que a fatura fecha (`dia_fatura`).</summary>
    public int InvoiceDay { get; private set; }
    /// <summary>Dia do mês do vencimento (`dia_vencimento`, opcional).</summary>
    public int? DueDay { get; private set; }
    /// <summary>Id no sistema antigo (`cartoes.id`); permite reimportar sem duplicar.</summary>
    /// <summary>Bandeira (Mastercard, Visa…); opcional.</summary>
    public string? Brand { get; private set; }
    /// <summary>Cor de identificação (#RRGGBB) usada no visual do cartão; opcional.</summary>
    public string? Color { get; private set; }
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Card() { }

    public static Card Create(Guid userId, string? name, decimal limit, int invoiceDay, int? dueDay, DateTime now,
        string? brand = null, string? color = null)
    {
        var card = new Card { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        card.Apply(name, limit, invoiceDay, dueDay, brand, color);
        return card;
    }

    public void LinkLegacy(int legacyId) => LegacyId = legacyId;

    public void Update(string? name, decimal limit, int invoiceDay, int? dueDay, string? brand = null, string? color = null) =>
        Apply(name, limit, invoiceDay, dueDay, brand, color);

    private void Apply(string? name, decimal limit, int invoiceDay, int? dueDay, string? brand, string? color)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60)
            throw new DomainException("Informe o nome do cartão (até 60 caracteres).");
        if (limit <= 0 || limit > 10_000_000m)
            throw new DomainException("Informe um limite maior que zero.");
        if (invoiceDay is < 1 or > 31)
            throw new DomainException("O dia da fatura deve estar entre 1 e 31.");
        if (dueDay is < 1 or > 31)
            throw new DomainException("O dia do vencimento deve estar entre 1 e 31.");

        brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();
        if (brand is { Length: > 30 }) throw new DomainException("A bandeira deve ter até 30 caracteres.");
        color = string.IsNullOrWhiteSpace(color) ? null : color.Trim();
        if (color is not null && !System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$"))
            throw new DomainException("Cor inválida.");

        Name = name;
        Brand = brand;
        Color = color;
        Limit = decimal.Round(limit, 2);
        InvoiceDay = invoiceDay;
        DueDay = dueDay;
    }
}
