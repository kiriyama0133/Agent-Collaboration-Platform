using Genocs.Common.CQRS.Events;

namespace MafService.Contracts.Events;

public class DemoEventOccurred : IIntegrationEvent
{
    public string? Payload { get; init; }
    public int Value { get; init; }
}
