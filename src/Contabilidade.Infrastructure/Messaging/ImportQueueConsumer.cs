using System.Text.Json;
using Contabilidade.Application.Imports;
using Contabilidade.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Contabilidade.Infrastructure.Messaging;

/// <summary>
/// Lê a fila de importações e grava no banco. Uma mensagem por vez (o SQLite aceita um escritor), confirmação manual só
/// depois do commit, reentrega em falha temporária e, esgotadas as tentativas, vai para a fila de mortos.
/// Se o RabbitMQ estiver fora do ar quando a API sobe, tenta de novo a cada 5 s sem derrubar a API.
/// </summary>
public sealed class ImportQueueConsumer(IOptions<RabbitMqOptions> options, IServiceScopeFactory scopes, ILogger<ImportQueueConsumer> log) : BackgroundService
{
    private const int MaxAttempts = 5;
    private readonly RabbitMqOptions _o = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var connection = await ImportQueueTopology.Factory(_o, "contabilidade-api-consumer").CreateConnectionAsync(stop);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stop);
                await ImportQueueTopology.DeclareAsync(channel, _o, stop);
                await channel.BasicQosAsync(0, 1, false, stop);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += (_, ea) => HandleAsync(channel, ea, stop);
                await channel.BasicConsumeAsync(_o.Queue, autoAck: false, consumer, stop);
                log.LogInformation("Consumidor da fila {Queue} ativo.", _o.Queue);

                // Fica vivo enquanto a conexão existir (a biblioteca reconecta sozinha se o broker reiniciar).
                await Task.Delay(Timeout.Infinite, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Não consegui consumir a fila de importações; tentando de novo em 5 s.");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stop); } catch (OperationCanceledException) { }
            }
        }
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken stop)
    {
        ImportMessage? message = null;
        try
        {
            message = JsonSerializer.Deserialize<ImportMessage>(ea.Body.Span, JsonSerializerOptions.Web)
                ?? throw new JsonException("mensagem vazia");
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ProcessStatementImport>().ExecuteAsync(message, stop);
            await channel.BasicAckAsync(ea.DeliveryTag, false, stop); // só confirma depois do commit no banco
            log.LogInformation("Importação {JobId} gravada ({Count} lançamentos).", message.JobId, message.Items.Count);
        }
        catch (Exception ex) when (ex is JsonException or DomainException)
        {
            // Mensagem ilegível ou dados inválidos: repetir não adianta.
            log.LogError(ex, "Importação descartada para a fila de mortos.");
            await FailAsync(message, ex.Message, stop);
            await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true, CancellationToken.None); // desligando: volta para a fila
        }
        catch (Exception ex)
        {
            var attempts = DeliveryCount(ea) + 1;
            log.LogError(ex, "Falha ao gravar a importação (tentativa {Attempt} de {Max}).", attempts, MaxAttempts);
            if (attempts >= MaxAttempts)
            {
                await FailAsync(message, "Não foi possível gravar a importação após várias tentativas.", stop);
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false, stop);
            }
            else
            {
                try { await Task.Delay(TimeSpan.FromSeconds(2), stop); } catch (OperationCanceledException) { }
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true, CancellationToken.None);
            }
        }
    }

    private async Task FailAsync(ImportMessage? message, string error, CancellationToken ct)
    {
        if (message is null) return;
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ProcessStatementImport>().FailAsync(message.JobId, error, ct);
        }
        catch (Exception ex) { log.LogError(ex, "Não consegui registrar a falha da importação {JobId}.", message.JobId); }
    }

    private static long DeliveryCount(BasicDeliverEventArgs ea) =>
        ea.BasicProperties.Headers is { } h && h.TryGetValue("x-delivery-count", out var v) && v is long n ? n : 0;
}
