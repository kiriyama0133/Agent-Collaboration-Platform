using Maf.Application.Exceptions;
using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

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
