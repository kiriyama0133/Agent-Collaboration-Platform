using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class DeleteConversationOutput(Guid conversationId) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
}
