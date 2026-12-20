using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Contabilidade.Infrastructure.Persistence;

/// <summary>Copia o conteúdo de um banco para outro com o mesmo modelo (usado na saída do SQLite para o MySQL).</summary>
public static class DatabaseCopier
{
    public sealed record Report(bool Ok, IReadOnlyList<string> Lines);

    /// <summary>Copia todas as tabelas de <paramref name="source"/> para <paramref name="target"/> em uma transação.</summary>
    public static async Task<Report> CopyAsync(AppDbContext source, AppDbContext target, bool dryRun)
    {
        var types = source.Model.GetEntityTypes().Where(t => !t.IsOwned() && !t.HasSharedClrType).ToList();
        var lines = new List<string>();
        var ok = true;

        await using var tx = await target.Database.BeginTransactionAsync();
        var copy = typeof(DatabaseCopier).GetMethod(nameof(CopySetAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
        var stats = new List<(string Table, int Copied, int Skipped)>();
        foreach (var t in types)
        {
            var task = (Task<(int, int)>)copy.MakeGenericMethod(t.ClrType).Invoke(null, [source, target, t])!;
            var (copied, skipped) = await task;
            stats.Add((t.GetTableName() ?? t.ClrType.Name, copied, skipped));
        }
        await target.SaveChangesAsync();

        // Conferência: o que existia no SQLite tem de existir no MySQL (linhas semeadas pelas migrações contam como existentes).
        var verify = typeof(DatabaseCopier).GetMethod(nameof(CountAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var (t, s) in types.Zip(stats))
        {
            var src = await (Task<int>)verify.MakeGenericMethod(t.ClrType).Invoke(null, [source])!;
            var dst = await (Task<int>)verify.MakeGenericMethod(t.ClrType).Invoke(null, [target])!;
            var match = dst >= src;
            ok &= match;
            lines.Add($"{s.Table,-22} origem {src,5}  copiadas {s.Copied,5}  já existiam {s.Skipped,3}  destino {dst,5}  {(match ? "ok" : "DIVERGE")}");
        }

        if (dryRun || !ok) await tx.RollbackAsync();
        else await tx.CommitAsync();
        if (!dryRun && !ok) lines.Add("Transação desfeita: nada foi gravado.");
        return new Report(ok, lines);
    }

    private static async Task<(int Copied, int Skipped)> CopySetAsync<T>(AppDbContext source, AppDbContext target, IEntityType type)
        where T : class
    {
        var key = target.Model.FindEntityType(typeof(T))!.FindPrimaryKey()!;
        var rows = await source.Set<T>().AsNoTracking().ToListAsync();
        int copied = 0, skipped = 0;
        foreach (var row in rows)
        {
            var keyValues = key.Properties.Select(p => p.GetGetter().GetClrValue(row)).ToArray();
            // Categorias/subcategorias de sistema já foram semeadas pela migração.
            if (await target.Set<T>().FindAsync(keyValues) is not null) { skipped++; continue; }
            await target.Set<T>().AddAsync(row);
            copied++;
        }
        return (copied, skipped);
    }

    private static Task<int> CountAsync<T>(AppDbContext db) where T : class => db.Set<T>().CountAsync();
}
