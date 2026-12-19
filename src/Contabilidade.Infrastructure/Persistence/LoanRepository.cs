using Contabilidade.Domain.Loans;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class LoanRepository(AppDbContext db) : ILoanRepository
{
    public void Remove(Loan loan) => db.Loans.Remove(loan);

    public async Task<List<Loan>> ListAsync(Guid userId, CancellationToken ct) =>
        (await db.Loans.AsNoTracking().Where(l => l.UserId == userId).ToListAsync(ct))
            // SQLite não ordena DateOnly/DateTime de forma confiável em SQL; ordena em memória.
            .OrderByDescending(l => l.ContractedAt).ThenByDescending(l => l.CreatedAt).ToList();

    public async Task<decimal> OutstandingDebtAsync(Guid userId, CancellationToken ct) =>
        // SQLite não soma decimal no servidor: traz os valores e soma em memória.
        (await db.Loans.Where(l => l.UserId == userId).SelectMany(l => l.Installments)
            .Where(i => i.Status != InstallmentStatus.Paid).Select(i => i.OriginalAmount).ToListAsync(ct)).Sum();

    public Task<Loan?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Loans.Include(l => l.Installments).Include(l => l.Payments)
            .FirstOrDefaultAsync(l => l.Id == id && l.UserId == userId, ct);

    public async Task<HashSet<Guid>> ImportedLegacyIdsAsync(Guid userId, CancellationToken ct) =>
        (await db.Loans.Where(l => l.UserId == userId && l.LegacyId != null).Select(l => l.LegacyId!.Value).ToListAsync(ct)).ToHashSet();

    public async Task AddAsync(Loan loan, CancellationToken ct) => await db.Loans.AddAsync(loan, ct);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
