using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public sealed class PinConversationOutput(Guid conversationId, bool isPinned) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
    public bool IsPinned { get; } = isPinned;
}
