using Contabilidade.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class TransactionRepository(AppDbContext db) : ITransactionRepository
{
    public Task<List<Transaction>> ListUntilAsync(Guid userId, DateOnly until, CancellationToken ct) =>
        // Filtro conservador no banco (a data efetiva é Date ou PaymentDate); o refinamento é feito em memória.
        db.Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && !t.IsSkipped && (t.Date <= until || t.PaymentDate <= until || t.SettledOn <= until))
            .ToListAsync(ct);

    public async Task<List<Transaction>> ListMonthAsync(Guid userId, int year, int month, CancellationToken ct)
    {
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        var found = await db.Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && !t.IsSkipped
                && ((t.Date >= start && t.Date <= end) || (t.PaymentDate >= start && t.PaymentDate <= end) || (t.SettledOn >= start && t.SettledOn <= end)))
            .ToListAsync(ct);
        return found.Where(t => t.EffectiveDate >= start && t.EffectiveDate <= end).ToList();
    }

    public async Task<List<Transaction>> ListRangeAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var found = await db.Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && !t.IsSkipped
                && ((t.Date >= from && t.Date <= to) || (t.PaymentDate >= from && t.PaymentDate <= to) || (t.SettledOn >= from && t.SettledOn <= to)))
            .ToListAsync(ct);
        return found.Where(t => t.EffectiveDate >= from && t.EffectiveDate <= to).ToList();
    }

    public Task<List<Transaction>> ListPendingForGoalAsync(Guid userId, Guid? goalId, CancellationToken ct) =>
        db.Transactions.Where(t => t.UserId == userId && t.GoalId != null && (goalId == null || t.GoalId == goalId)
            && t.Status == TransactionStatus.Pending && !t.IsSkipped).ToListAsync(ct);

    public Task<List<Transaction>> ListCardInvoiceAsync(Guid userId, Guid cardId, DateOnly from, DateOnly to, CancellationToken ct) =>
        db.Transactions.Where(t => t.UserId == userId && t.CardId == cardId && t.PaymentDate >= from && t.PaymentDate <= to)
            .ToListAsync(ct);

    public async Task<List<Transaction>> ListPurchaseAsync(Guid userId, Transaction anchor, CancellationToken ct)
    {
        if (anchor.InstallmentGroupId is not { } group) return [anchor];
        return await db.Transactions.Where(t => t.UserId == userId && t.InstallmentGroupId == group).ToListAsync(ct);
    }

    public async Task<Dictionary<Guid, decimal>> CommittedByCardAsync(Guid userId, CancellationToken ct)
    {
        // SQLite não soma decimal no servidor: agrega em memória.
        var pending = await db.Transactions.AsNoTracking()
            .Where(t => t.UserId == userId && t.CardId != null && t.Status == TransactionStatus.Pending)
            .Select(t => new { CardId = t.CardId!.Value, t.Amount })
            .ToListAsync(ct);
        return pending.GroupBy(x => x.CardId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
    }

    public Task<List<Transaction>> ListRecurringAsync(Guid userId, CancellationToken ct) =>
        db.Transactions.Where(t => t.UserId == userId && t.RecurrenceId != null).ToListAsync(ct);

    public Task<Transaction?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Transactions.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, ct);

    public void Remove(Transaction transaction) => db.Transactions.Remove(transaction);

    public async Task<Dictionary<int, Transaction>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct) =>
        (await db.Transactions.Where(t => t.UserId == userId && t.LegacyId != null).ToListAsync(ct))
            .ToDictionary(t => t.LegacyId!.Value);

    public Task AddRangeAsync(IEnumerable<Transaction> transactions, CancellationToken ct) =>
        db.Transactions.AddRangeAsync(transactions, ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
