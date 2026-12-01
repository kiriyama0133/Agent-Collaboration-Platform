using MafService.Application.Exceptions;
using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class PinConversationInput : IInputType
{
    public Guid ConversationId { get; }

    public bool Pinned { get; }

    public PinConversationInput(Guid conversationId, bool pinned)
    {
        if (conversationId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(conversationId)} cannot be empty.");
        }

        ConversationId = conversationId;
        Pinned = pinned;
    }
}
