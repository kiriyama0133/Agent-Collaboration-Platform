using MafService.Application.Interfaces;

namespace MafService.Application.Boundaries.Conversations;

public sealed class CreateConversationOutput(
    Guid conversationId,
    string title,
    string agentId,
    string modelId,
    int status,
    int lastSequence,
    DateTime createdAt,
    DateTime updatedAt) : IOutputType
{
    public Guid ConversationId { get; } = conversationId;
    public string Title { get; } = title;
    public string AgentId { get; } = agentId;
    public string ModelId { get; } = modelId;
    public int Status { get; } = status;
    public int LastSequence { get; } = lastSequence;
    public DateTime CreatedAt { get; } = createdAt;
    public DateTime UpdatedAt { get; } = updatedAt;
}
