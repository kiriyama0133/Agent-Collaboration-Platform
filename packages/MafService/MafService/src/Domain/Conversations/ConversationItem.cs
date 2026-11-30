using Genocs.Common.CQRS.Events;

namespace MafService.Domain.Conversations;

/// <summary>
/// ConversationItem Aggregate Root: combines relational indexing columns (ConversationId, Sequence, Role, CreatedAt)
/// with a PostgreSQL JSONB payload (ContentJson) for multi-modal messages, tool calls, and reasoning traces.
/// </summary>
public class ConversationItem : IConversationItem
{
    public Guid Id { get; protected set; }
    public Guid ConversationId { get; protected set; }
    public int Sequence { get; protected set; }
    public string Role { get; protected set; } = string.Empty;
    public string ContentJson { get; protected set; } = "{}";
    public DateTime CreatedAt { get; protected set; }

    // 本轮模型用量（assistant 条目才有），null 表示老数据或端点没回 usage
    public int? InputTokens { get; protected set; }
    public int? OutputTokens { get; protected set; }
    public int? CachedInputTokens { get; protected set; }
    public int? ReasoningTokens { get; protected set; }

    public IReadOnlyCollection<IEvent> DomainEvents => [];

    protected ConversationItem()
    {
    }

    public bool IsTransient() => Id == Guid.Empty;

    public void AddDomainEvent(IEvent @event)
    {
    }

    public void ClearDomainEvents()
    {
    }
}
