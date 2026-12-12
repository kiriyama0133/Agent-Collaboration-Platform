using Maf.Application.Exceptions;
using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public sealed class RenameConversationInput : IInputType
{
    public Guid ConversationId { get; }
    public string Title { get; }

    public RenameConversationInput(Guid conversationId, string? title)
    {
        if (conversationId == Guid.Empty)
        {
            throw new InputValidationException($"{nameof(conversationId)} cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InputValidationException($"{nameof(title)} cannot be null or empty.");
        }

        if (title.Trim().Length > 200)
        {
            throw new InputValidationException($"{nameof(title)} cannot exceed 200 characters.");
        }

        ConversationId = conversationId;
        Title = title.Trim();
    }
}
