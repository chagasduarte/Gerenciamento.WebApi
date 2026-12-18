using RabbitMQ.Client;

namespace Contabilidade.Infrastructure.Messaging;

internal static class ImportQueueTopology
{
    /// <summary>
    /// Filas "quorum" (replicadas e sempre duráveis). Mensagem que estoura as tentativas vai para a fila de mortos,
    /// onde fica guardada para análise em vez de se perder. Publicador e consumidor declaram igual (idempotente).
    /// </summary>
    public static async Task DeclareAsync(IChannel channel, RabbitMqOptions o, CancellationToken ct)
    {
        await channel.QueueDeclareAsync(o.DeadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await channel.QueueDeclareAsync(o.Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = o.DeadLetterQueue,
            }, cancellationToken: ct);
    }

    public static ConnectionFactory Factory(RabbitMqOptions o, string clientName) => new()
    {
        HostName = o.Host, Port = o.Port, UserName = o.User, Password = o.Password, VirtualHost = o.VirtualHost,
        AutomaticRecoveryEnabled = true, NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
        RequestedConnectionTimeout = TimeSpan.FromSeconds(8), ClientProvidedName = clientName,
    };
}
