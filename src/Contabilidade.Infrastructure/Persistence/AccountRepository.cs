using Contabilidade.Domain.Accounts;
using Contabilidade.Domain.Investments;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class AccountRepository(AppDbContext db) : IAccountRepository
{
    public async Task<List<Account>> ListAsync(Guid userId, CancellationToken ct) =>
        (await db.Accounts.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct))
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<Account?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct);

    public async Task AddAsync(Account account, CancellationToken ct) => await db.Accounts.AddAsync(account, ct);
    public void Remove(Account account) => db.Accounts.Remove(account);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class InvestmentRepository(AppDbContext db) : IInvestmentRepository
{
    public async Task<List<Investment>> ListAsync(Guid userId, CancellationToken ct) =>
        (await db.Investments.AsNoTracking().Where(i => i.UserId == userId).ToListAsync(ct))
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public Task<Investment?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Investments.FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, ct);

    public async Task AddAsync(Investment investment, CancellationToken ct) => await db.Investments.AddAsync(investment, ct);
    public void Remove(Investment investment) => db.Investments.Remove(investment);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
