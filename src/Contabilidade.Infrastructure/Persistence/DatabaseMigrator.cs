using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    /// <summary>Aplica as migrações pendentes (cria o esquema na primeira subida).</summary>
    public static Task MigrateAsync(this AppDbContext db, CancellationToken ct = default) =>
        db.Database.MigrateAsync(ct);
}
