using System.Text.Json;
using Contabilidade.Application.Imports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Contabilidade.Infrastructure.Messaging;

/// <summary>
/// Publica a importação na fila com mensagem persistente e confirmação do broker: o método só retorna depois que o
/// RabbitMQ garantiu que guardou. Qualquer falha vira <see cref="QueueUnavailableException"/> (nada fica pela metade).
/// </summary>
public sealed class RabbitMqImportQueue(IOptions<RabbitMqOptions> options, ILogger<RabbitMqImportQueue> log) : IImportQueue, IAsyncDisposable
{
    private readonly RabbitMqOptions _o = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1); // o canal com confirmações não é concorrente
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(ImportMessage message, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await _gate.WaitAsync(timeout.Token);
        try
        {
            var channel = await EnsureChannelAsync(timeout.Token);
            var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
            var props = new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = message.JobId.ToString() };
            await channel.BasicPublishAsync("", _o.Queue, mandatory: true, props, body, timeout.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogError(ex, "Falha ao publicar a importação {JobId} na fila.", message.JobId);
            await ResetAsync();
            throw new QueueUnavailableException("A fila de importação está indisponível.", ex);
        }
        finally { _gate.Release(); }
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true } open) return open;
        await ResetAsync();
        _connection = await ImportQueueTopology.Factory(_o, "contabilidade-api-publisher").CreateConnectionAsync(ct);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        await ImportQueueTopology.DeclareAsync(_channel, _o, ct);
        return _channel;
    }

    private async Task ResetAsync()
    {
        try { if (_channel is not null) await _channel.DisposeAsync(); } catch { /* já caiu */ }
        try { if (_connection is not null) await _connection.DisposeAsync(); } catch { /* já caiu */ }
        _channel = null; _connection = null;
    }

    public async ValueTask DisposeAsync() => await ResetAsync();
}
