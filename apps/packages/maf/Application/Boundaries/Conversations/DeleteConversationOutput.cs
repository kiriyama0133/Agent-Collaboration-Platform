using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public sealed class DeleteConversationOutput(Guid conversationId) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
}
