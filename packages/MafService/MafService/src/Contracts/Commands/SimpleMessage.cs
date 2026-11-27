using Genocs.Common.CQRS.Commands;

namespace MafService.Contracts.Commands;

public class SimpleMessage : ICommand
{
    public required string MessageId { get; init; }

    public required string MessageBody { get; init; }
}