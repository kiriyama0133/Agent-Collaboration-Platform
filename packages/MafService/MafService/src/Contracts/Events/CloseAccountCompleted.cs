using Genocs.Common.CQRS.Events;

namespace MafService.Contracts.Events;

public sealed class CloseAccountCompleted : IEvent
{
    public Guid AccountId { get; init; }
}
