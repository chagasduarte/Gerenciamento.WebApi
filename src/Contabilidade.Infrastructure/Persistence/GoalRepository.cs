using Contabilidade.Domain.Goals;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class GoalRepository(AppDbContext db) : IGoalRepository
{
    public async Task<List<Goal>> ListAsync(Guid userId, CancellationToken ct) =>
        (await db.Goals.AsNoTracking().Where(g => g.UserId == userId).ToListAsync(ct))
            .OrderByDescending(g => g.CreatedAt).ToList();

    public Task<Goal?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.Goals.FirstOrDefaultAsync(g => g.Id == id && g.UserId == userId, ct);

    public async Task<Dictionary<int, Goal>> ImportedByLegacyIdAsync(Guid userId, CancellationToken ct) =>
        (await db.Goals.Where(g => g.UserId == userId && g.LegacyId != null).ToListAsync(ct))
            .ToDictionary(g => g.LegacyId!.Value);

    public async Task AddAsync(Goal goal, CancellationToken ct) => await db.Goals.AddAsync(goal, ct);
    public void Remove(Goal goal) => db.Goals.Remove(goal);
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
