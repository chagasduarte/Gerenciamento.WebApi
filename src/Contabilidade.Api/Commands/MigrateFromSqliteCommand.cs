using Contabilidade.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Contabilidade.Api.Commands;

/// <summary>
/// dotnet Contabilidade.Api.dll migrate-from-sqlite &lt;banco.db&gt; [--dry-run]
/// Cópia única dos dados do banco SQLite antigo para o MySQL configurado (o esquema já foi criado pelas migrações
/// na subida). Só roda em um MySQL sem usuários, copia tudo em UMA transação e confere as contagens no fim.
/// Com --dry-run faz tudo e desfaz, para ensaiar sem alterar nada.
/// </summary>
public static class MigrateFromSqliteCommand
{
    public const string Name = "migrate-from-sqlite";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var file = args.FirstOrDefault(a => !a.StartsWith("--"));
        var dryRun = args.Contains("--dry-run");
        if (file is null || !File.Exists(file))
        {
            Console.Error.WriteLine("Uso: migrate-from-sqlite <banco.db> [--dry-run]");
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        await using var target = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Abre o SQLite somente leitura: o banco antigo nunca é alterado.
        await using var source = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={file};Mode=ReadOnly").Options);

        if (await target.Users.AnyAsync())
        {
            Console.Error.WriteLine("O MySQL de destino já tem usuários. A cópia só roda em um banco vazio (recrie o banco se precisar repetir).");
            return 3;
        }

        try
        {
            var report = await DatabaseCopier.CopyAsync(source, target, dryRun);
            foreach (var line in report.Lines) Console.WriteLine(line);
            Console.WriteLine(dryRun
                ? "ENSAIO concluído: nada foi gravado no MySQL."
                : report.Ok ? "Cópia concluída e conferida." : "Cópia gravada, mas as contagens NÃO batem. Confira antes de usar.");
            return report.Ok ? 0 : 4;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Falha na cópia (nada foi gravado): {ex.GetBaseException().Message}");
            return 1;
        }
    }
}
