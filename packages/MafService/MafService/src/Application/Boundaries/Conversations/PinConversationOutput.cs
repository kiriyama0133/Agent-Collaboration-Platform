using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class PinConversationOutput(Guid conversationId, bool isPinned) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
    public bool IsPinned { get; } = isPinned;
}
