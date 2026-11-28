using Genocs.Common.CQRS.Commands;
using Genocs.Common.CQRS.Events;
using MafService.Application.Services;
using MassTransit;

namespace MafService.Infrastructure.MassTransitSB;

/// <summary>
/// Cross-process service bus client backed by MassTransit (RabbitMQ + EF Core Outbox).
/// Registered as Scoped so <see cref="IPublishEndpoint"/> and <see cref="ISendEndpointProvider"/>
/// participate in the current <see cref="PersistenceLayer.PostgreSQL.GenocsContext"/> Outbox transaction.
/// </summary>
public sealed class MassTransitServiceBusClient(
    IPublishEndpoint publishEndpoint,
    ISendEndpointProvider sendEndpointProvider) : IServiceBusClient
{
    private readonly IPublishEndpoint _publishEndpoint = publishEndpoint ?? throw new ArgumentNullException(nameof(publishEndpoint));
    private readonly ISendEndpointProvider _sendEndpointProvider = sendEndpointProvider ?? throw new ArgumentNullException(nameof(sendEndpointProvider));

    public async Task SendCommandAsync<T>(T command, CancellationToken cancellationToken = default)
        where T : ICommand
    {
        await _publishEndpoint.Publish(command, cancellationToken);
    }

    public async Task PublishEventAsync<T>(T message, CancellationToken cancellationToken = default)
        where T : IEvent
    {
        await _publishEndpoint.Publish(message, cancellationToken);
    }
}
