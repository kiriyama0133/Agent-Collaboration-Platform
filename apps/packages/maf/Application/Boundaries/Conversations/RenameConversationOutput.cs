using Maf.Application.Interfaces;

namespace Maf.Application.Boundaries.Conversations;

public sealed class RenameConversationOutput(
    Guid conversationId,
    string title,
    DateTime updatedAt) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
    public string Title { get; } = title;
    public DateTime UpdatedAt { get; } = updatedAt;
}
