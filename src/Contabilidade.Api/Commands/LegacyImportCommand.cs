using System.Text.Json;
using Contabilidade.Application.Legacy;
using Contabilidade.Domain.Common;

namespace Contabilidade.Api.Commands;

/// <summary>
/// dotnet Contabilidade.Api.dll import-legacy &lt;arquivo.json&gt; [--email outro@email.com]
/// Importa a exportação do sistema antigo (tools/legacy-export.sql) para o usuário novo.
/// </summary>
public static class LegacyImportCommand
{
    public const string Name = "import-legacy";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var file = args.FirstOrDefault(a => !a.StartsWith("--"));
        var emailIdx = Array.IndexOf(args, "--email");
        var email = emailIdx >= 0 && emailIdx + 1 < args.Length ? args[emailIdx + 1] : null;

        if (file is null || !File.Exists(file))
        {
            Console.Error.WriteLine("Uso: import-legacy <arquivo.json> [--email novo@email.com]");
            return 2;
        }

        try
        {
            var data = JsonSerializer.Deserialize<LegacyExport>(await File.ReadAllTextAsync(file))
                       ?? throw new DomainException("Arquivo vazio.");
            await using var scope = services.CreateAsyncScope();
            var summary = await scope.ServiceProvider.GetRequiredService<ImportLegacyData>()
                .ExecuteAsync(data, email, CancellationToken.None);

            Console.WriteLine($"Usuário antigo #{data.User.Id} vinculado a {email ?? data.User.Email}.");
            Console.WriteLine($"Cartões: {summary.CardsCreated} criados, {summary.CardsLinked} vinculados a existentes.");
            Console.WriteLine($"Categorias: {summary.CategoriesCreated} criadas; subcategorias: {summary.SubcategoriesCreated} criadas.");
            Console.WriteLine($"Orçamentos: {summary.BudgetsImported} importados.");
            Console.WriteLine($"Objetivos: {summary.GoalsImported} importados.");
            Console.WriteLine($"Empréstimos: {summary.LoansImported} importados.");
            Console.WriteLine($"Planejados recorrentes: {summary.PlannedImported} importados.");
            Console.WriteLine($"Lançamentos: {summary.TransactionsImported} importados, {summary.TransactionsSkipped} já existiam; {summary.TransactionsCategorized} com categoria.");
            return 0;
        }
        catch (Exception ex) when (ex is DomainException or JsonException)
        {
            Console.Error.WriteLine($"Importação cancelada (nada foi gravado): {ex.Message}");
            return 1;
        }
    }
}
