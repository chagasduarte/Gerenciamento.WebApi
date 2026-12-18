using Contabilidade.Application.Imports;
using Microsoft.Extensions.DependencyInjection;

namespace Contabilidade.Infrastructure.Messaging;

/// <summary>Sem RabbitMQ configurado (desenvolvimento local): grava na hora, no mesmo processo, usando o mesmo caso de uso do consumidor.</summary>
public sealed class InlineImportQueue(IServiceScopeFactory scopes) : IImportQueue
{
    public async Task PublishAsync(ImportMessage message, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ProcessStatementImport>().ExecuteAsync(message, ct);
    }
}
