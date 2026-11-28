namespace MafService.Infrastructure.MassTransitSB;

public sealed class MassTransitSettings
{
    public const string Position = "MassTransitSettings";

    public string HostName { get; set; } = "localhost";
    public ushort Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string QueueName { get; set; } = "maf-service-queue";
    public bool UseInMemory { get; set; }
    public bool UseOutbox { get; set; } = true;
}
