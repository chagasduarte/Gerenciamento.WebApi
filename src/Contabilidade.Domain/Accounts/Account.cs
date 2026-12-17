using Contabilidade.Domain.Common;

namespace Contabilidade.Domain.Accounts;

public enum AccountType { Checking, Savings, Wallet, Other }

/// <summary>Conta onde o dinheiro está (corrente, poupança, carteira). O saldo é informado pelo usuário.</summary>
public sealed class Account : Entity<Guid>, IAggregateRoot
{
    public const decimal MaxAmount = 9_999_999_999.99m;

    public Guid UserId { get; private set; }
    public string Name { get; private set; } = default!;
    public AccountType Type { get; private set; }
    /// <summary>Pode ser negativo (cheque especial).</summary>
    public decimal Balance { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private Account() { }

    public static Account Create(Guid userId, string? name, AccountType type, decimal balance, DateTime now)
    {
        var account = new Account { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
        account.Update(name, type, balance, now);
        return account;
    }

    public void Update(string? name, AccountType type, decimal balance, DateTime now)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80) throw new DomainException("Informe o nome da conta (até 80 caracteres).");
        if (!Enum.IsDefined(type)) throw new DomainException("Tipo de conta inválido.");
        if (Math.Abs(balance) > MaxAmount) throw new DomainException("Saldo fora do limite permitido.");
        Name = name;
        Type = type;
        Balance = decimal.Round(balance, 2);
        UpdatedAt = now;
    }
}

public interface IAccountRepository
{
    Task<List<Account>> ListAsync(Guid userId, CancellationToken ct);
    Task<Account?> GetAsync(Guid id, Guid userId, CancellationToken ct);
    Task AddAsync(Account account, CancellationToken ct);
    void Remove(Account account);
    Task SaveChangesAsync(CancellationToken ct);
}
