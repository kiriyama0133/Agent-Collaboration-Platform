using Genocs.Common.CQRS.Events;

namespace MafService.Contracts.Events;

public class IntegrationEventIssued : IIntegrationEvent
{
    public string? Title { get; init; }
}
