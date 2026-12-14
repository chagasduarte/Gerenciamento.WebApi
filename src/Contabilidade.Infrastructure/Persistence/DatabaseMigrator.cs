using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    private const string BaselineMigration = "20261214033133_InitialCreate";

    /// <summary>
    /// Aplica as migrações. Bancos criados antes das migrações (via EnsureCreated) já têm a tabela
    /// `users`: nesse caso a migração inicial é marcada como aplicada em vez de recriar a tabela.
    /// </summary>
    public static async Task MigrateAsync(this AppDbContext db, CancellationToken ct = default)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).Any();
        if (!applied && await TableExistsAsync(db, "users", ct))
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS \"__EFMigrationsHistory\" (" +
                "\"MigrationId\" TEXT NOT NULL CONSTRAINT \"PK___EFMigrationsHistory\" PRIMARY KEY, " +
                "\"ProductVersion\" TEXT NOT NULL)", ct);
            await db.Database.ExecuteSqlRawAsync(
                "INSERT OR IGNORE INTO \"__EFMigrationsHistory\" VALUES ({0}, {1})",
                [BaselineMigration, "10.0.0"], ct);
        }
        await db.Database.MigrateAsync(ct);
    }

    private static async Task<bool> TableExistsAsync(AppDbContext db, string table, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State != System.Data.ConnectionState.Open;
        if (wasClosed) await conn.OpenAsync(ct);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$n";
            var p = cmd.CreateParameter(); p.ParameterName = "$n"; p.Value = table; cmd.Parameters.Add(p);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
        }
        finally { if (wasClosed) await conn.CloseAsync(); }
    }
}
