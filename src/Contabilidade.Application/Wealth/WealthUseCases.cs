using Contabilidade.Application.Abstractions;
using Contabilidade.Application.Common;
using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Common;
using Contabilidade.Domain.Investments;
using Contabilidade.Domain.Loans;
using Contabilidade.Domain.Users;

namespace Contabilidade.Application.Wealth;

public sealed record AccountDto(Guid Id, string Name, string Type, decimal Balance);
public sealed record SaveAccountCommand(string? Name, string? Type, decimal Balance);

public sealed record InvestmentDto(
    Guid Id, string Name, string Type, string? Institution, decimal InvestedAmount, decimal CurrentValue, decimal Profit, decimal ProfitPercent);
public sealed record SaveInvestmentCommand(string? Name, string? Type, string? Institution, decimal InvestedAmount, decimal CurrentValue);

/// <param name="Total">Contas + investimentos (valor atual) − saldo devedor dos empréstimos.</param>
public sealed record NetWorthDto(
    decimal Accounts, decimal InvestedAmount, decimal InvestmentsValue, decimal InvestmentsProfit, decimal LoanDebt, decimal Total);

internal static class WealthMapper
{
    public static AccountDto ToDto(Account a) => new(a.Id, a.Name, a.Type.ToString(), a.Balance);

    public static InvestmentDto ToDto(Investment i) =>
        new(i.Id, i.Name, i.Type.ToString(), i.Institution, i.InvestedAmount, i.CurrentValue, i.Profit, i.ProfitPercent);

    public static AccountType ParseAccountType(string? v) =>
        Enum.TryParse<AccountType>(v, true, out var t) && Enum.IsDefined(t) ? t
        : throw new DomainException("Tipo de conta inválido.");

    public static InvestmentType ParseInvestmentType(string? v) =>
        Enum.TryParse<InvestmentType>(v, true, out var t) && Enum.IsDefined(t) ? t
        : throw new DomainException("Tipo de investimento inválido.");
}

public sealed class ListAccounts(IAccountRepository accounts, IUserRepository users)
{
    public async Task<IReadOnlyList<AccountDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        return (await accounts.ListAsync(userId, ct)).Select(WealthMapper.ToDto).ToList();
    }
}

public sealed class CreateAccount(IAccountRepository accounts, IUserRepository users, IClock clock)
{
    public async Task<AccountDto> ExecuteAsync(Guid userId, SaveAccountCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var account = Account.Create(userId, c.Name, WealthMapper.ParseAccountType(c.Type), c.Balance, clock.UtcNow);
        await accounts.AddAsync(account, ct);
        await accounts.SaveChangesAsync(ct);
        return WealthMapper.ToDto(account);
    }
}

public sealed class UpdateAccount(IAccountRepository accounts, IUserRepository users, IClock clock)
{
    public async Task<AccountDto> ExecuteAsync(Guid userId, Guid id, SaveAccountCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var account = await accounts.GetAsync(id, userId, ct) ?? throw new NotFoundException("Conta não encontrada.");
        account.Update(c.Name, WealthMapper.ParseAccountType(c.Type), c.Balance, clock.UtcNow);
        await accounts.SaveChangesAsync(ct);
        return WealthMapper.ToDto(account);
    }
}

public sealed class DeleteAccount(IAccountRepository accounts, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var account = await accounts.GetAsync(id, userId, ct) ?? throw new NotFoundException("Conta não encontrada.");
        accounts.Remove(account);
        await accounts.SaveChangesAsync(ct);
    }
}

public sealed class ListInvestments(IInvestmentRepository investments, IUserRepository users)
{
    public async Task<IReadOnlyList<InvestmentDto>> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        return (await investments.ListAsync(userId, ct)).Select(WealthMapper.ToDto).ToList();
    }
}

public sealed class CreateInvestment(IInvestmentRepository investments, IUserRepository users, IClock clock)
{
    public async Task<InvestmentDto> ExecuteAsync(Guid userId, SaveInvestmentCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var inv = Investment.Create(userId, c.Name, WealthMapper.ParseInvestmentType(c.Type), c.Institution, c.InvestedAmount, c.CurrentValue, clock.UtcNow);
        await investments.AddAsync(inv, ct);
        await investments.SaveChangesAsync(ct);
        return WealthMapper.ToDto(inv);
    }
}

public sealed class UpdateInvestment(IInvestmentRepository investments, IUserRepository users, IClock clock)
{
    public async Task<InvestmentDto> ExecuteAsync(Guid userId, Guid id, SaveInvestmentCommand c, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var inv = await investments.GetAsync(id, userId, ct) ?? throw new NotFoundException("Investimento não encontrado.");
        inv.Update(c.Name, WealthMapper.ParseInvestmentType(c.Type), c.Institution, c.InvestedAmount, c.CurrentValue, clock.UtcNow);
        await investments.SaveChangesAsync(ct);
        return WealthMapper.ToDto(inv);
    }
}

public sealed class DeleteInvestment(IInvestmentRepository investments, IUserRepository users)
{
    public async Task ExecuteAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var inv = await investments.GetAsync(id, userId, ct) ?? throw new NotFoundException("Investimento não encontrado.");
        investments.Remove(inv);
        await investments.SaveChangesAsync(ct);
    }
}

/// <summary>Patrimônio: o que o usuário tem em contas e investimentos, menos o que ainda deve em empréstimos.</summary>
public sealed class GetNetWorth(IAccountRepository accounts, IInvestmentRepository investments, ILoanRepository loans, IUserRepository users)
{
    public async Task<NetWorthDto> ExecuteAsync(Guid userId, CancellationToken ct)
    {
        await UserGuard.EnsureRegisteredAsync(users, userId, ct);
        var accountsTotal = (await accounts.ListAsync(userId, ct)).Sum(a => a.Balance);
        var inv = await investments.ListAsync(userId, ct);
        var invested = inv.Sum(i => i.InvestedAmount);
        var value = inv.Sum(i => i.CurrentValue);
        var debt = await loans.OutstandingDebtAsync(userId, ct);
        return new(accountsTotal, invested, value, value - invested, debt, accountsTotal + value - debt);
    }
}
