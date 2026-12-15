using Contabilidade.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class TransactionRepository(AppDbContext db) : ITransactionRepository
{
    public Task<List<Transaction>> ListUntilAsync(Guid userId, DateOnly until, CancellationToken ct) =>
        // Filtro conservador no banco (a data efetiva é Date ou PaymentDate); o refinamento é feito em memória.
        db.Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && (t.Date <= until || t.PaymentDate <= until))
            .ToListAsync(ct);

    public async Task<HashSet<int>> LegacyIdsAsync(Guid userId, CancellationToken ct) =>
        (await db.Transactions.Where(t => t.UserId == userId && t.LegacyId != null)
            .Select(t => t.LegacyId!.Value).ToListAsync(ct)).ToHashSet();

    public Task AddRangeAsync(IEnumerable<Transaction> transactions, CancellationToken ct) =>
        db.Transactions.AddRangeAsync(transactions, ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
