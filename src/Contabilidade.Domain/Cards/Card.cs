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
    public int? LegacyId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Card() { }

    public static Card Create(Guid userId, string? name, decimal limit, int invoiceDay, int? dueDay, DateTime now)
    {
        var card = new Card { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        card.Apply(name, limit, invoiceDay, dueDay);
        return card;
    }

    public void LinkLegacy(int legacyId) => LegacyId = legacyId;

    public void Update(string? name, decimal limit, int invoiceDay, int? dueDay) =>
        Apply(name, limit, invoiceDay, dueDay);

    private void Apply(string? name, decimal limit, int invoiceDay, int? dueDay)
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

        Name = name;
        Limit = decimal.Round(limit, 2);
        InvoiceDay = invoiceDay;
        DueDay = dueDay;
    }
}
