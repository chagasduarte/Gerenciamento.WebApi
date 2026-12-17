using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Investments;

public enum InvestmentType { FixedIncome, Stocks, RealEstateFunds, Crypto, Other }

/// <summary>Dinheiro investido: quanto foi aplicado e quanto vale hoje (informado pelo usuário).</summary>
public sealed class Investment : Entity<Guid>, IAggregateRoot
{
    public const decimal MaxAmount = 9_999_999_999.99m;

    public Guid UserId { get; private set; }
    public string Name { get; private set; } = default!;
    public InvestmentType Type { get; private set; }
    public string? Institution { get; private set; }
    public decimal InvestedAmount { get; private set; }
    public decimal CurrentValue { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public decimal Profit => CurrentValue - InvestedAmount;
    /// <summary>Rentabilidade em % sobre o aplicado; zero se nada foi aplicado.</summary>
    public decimal ProfitPercent => InvestedAmount > 0 ? decimal.Round(Profit / InvestedAmount * 100m, 2) : 0m;

    private Investment() { }

    public static Investment Create(Guid userId, string? name, InvestmentType type, string? institution,
        decimal invested, decimal current, DateTime now)
    {
        var inv = new Investment { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        inv.Update(name, type, institution, invested, current, now);
        return inv;
    }

    public void Update(string? name, InvestmentType type, string? institution, decimal invested, decimal current, DateTime now)
    {
        name = name?.Trim();
        institution = string.IsNullOrWhiteSpace(institution) ? null : institution.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80) throw new DomainException("Informe o nome do investimento (até 80 caracteres).");
        if (institution is { Length: > 80 }) throw new DomainException("A instituição pode ter até 80 caracteres.");
        if (!Enum.IsDefined(type)) throw new DomainException("Tipo de investimento inválido.");
        if (invested < 0 || invested > MaxAmount) throw new DomainException("O valor aplicado não pode ser negativo.");
        if (current < 0 || current > MaxAmount) throw new DomainException("O valor atual não pode ser negativo.");
        Name = name;
        Type = type;
        Institution = institution;
        InvestedAmount = decimal.Round(invested, 2);
        CurrentValue = decimal.Round(current, 2);
        UpdatedAt = now;
    }
}

public interface IInvestmentRepository
{
    Task<List<Investment>> ListAsync(Guid userId, CancellationToken ct);
    Task<Investment?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task AddAsync(Investment investment, CancellationToken ct);
    void Remove(Investment investment);
    Task SaveChangesAsync(CancellationToken ct);
}
