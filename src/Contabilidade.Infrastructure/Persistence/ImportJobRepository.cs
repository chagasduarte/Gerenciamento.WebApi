using Contabilidade.Domain.Imports;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public sealed class ImportJobRepository(AppDbContext db) : IImportJobRepository
{
    public async Task AddAsync(ImportJob job, CancellationToken ct) => await db.ImportJobs.AddAsync(job, ct);

    public Task<ImportJob?> GetAsync(Guid id, Guid userId, CancellationToken ct) =>
        db.ImportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id && j.UserId == userId, ct);

    public Task<ImportJob?> GetForProcessingAsync(Guid id, CancellationToken ct) =>
        db.ImportJobs.FirstOrDefaultAsync(j => j.Id == id, ct);

    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
