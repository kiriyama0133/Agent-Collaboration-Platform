using Genocs.Common.Domain.Entities;

namespace MafService.Domain.Conversations;

/// <summary>
/// Aggregate root interface for an individual Conversation Item (chat message / tool call / reasoning payload stored as JSONB).
/// </summary>
public interface IConversationItem : IAggregateRoot<Guid>
{
    Guid ConversationId { get; }
    int Sequence { get; }
    string Role { get; }
    string ContentJson { get; }
    DateTime CreatedAt { get; }
    int? InputTokens { get; }
    int? OutputTokens { get; }
    int? CachedInputTokens { get; }
    int? ReasoningTokens { get; }
}
