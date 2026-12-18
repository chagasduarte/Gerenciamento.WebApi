namespace Contabilidade.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";

    /// <summary>Vazio = sem RabbitMQ (desenvolvimento): a importação é gravada na hora, sem fila.</summary>
    public string Host { get; set; } = "";
    public int Port { get; set; } = 5672;
    public string User { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string Queue { get; set; } = "statement-import";

    public bool Enabled => !string.IsNullOrWhiteSpace(Host);
    public string DeadLetterQueue => Queue + ".dead";
}
