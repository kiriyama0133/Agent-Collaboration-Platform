using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class DeleteConversationInput : IInputType
{
    public Guid ConversationId { get; }

    public DeleteConversationInput(Guid conversationId)
    {
        if (conversationId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(conversationId)} cannot be empty.");
        }

        ConversationId = conversationId;
    }
}
