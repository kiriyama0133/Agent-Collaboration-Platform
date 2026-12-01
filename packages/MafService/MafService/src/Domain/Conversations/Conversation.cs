using Genocs.Common.CQRS.Events;

namespace MafService.Domain.Conversations;

/// <summary>
/// Conversation Aggregate Root: manages session lifecycle, multi-tenant ownership, and monotonic message sequence allocation.
/// </summary>
public class Conversation : IConversation
{
    public Guid Id { get; protected set; }
    public string Title { get; protected set; } = string.Empty;
    public string AgentId { get; protected set; } = string.Empty;
    public Guid? UserId { get; protected set; }
    public Guid? TenantId { get; protected set; }
    public string ModelId { get; protected set; } = string.Empty;
    public int LastSequence { get; protected set; }
    public string MetadataJson { get; protected set; } = "{}";
    public ConversationStatus Status { get; protected set; } = ConversationStatus.Active;
    public bool IsPinned { get; protected set; }
    public DateTime CreatedAt { get; protected set; }
    public DateTime UpdatedAt { get; protected set; }

    public IReadOnlyCollection<IEvent> DomainEvents => [];

    protected Conversation()
    {
    }

    /// <summary>
    /// Allocates the next monotonic sequence number for a new <see cref="ConversationItem"/> in this conversation.
    /// </summary>
    public int NextSequence()
    {
        LastSequence++;
        UpdatedAt = DateTime.UtcNow;
        return LastSequence;
    }

    // UpdatedAt 是列表排序依据，只表示「最后一条消息的时间」。
    // 改名和置顶都不算内容活动，跟着改时间会让老会话莫名跳回顶部
    public void UpdateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException("Conversation title cannot be empty.");
        }

        Title = title.Trim();
    }

    public void SetPinned(bool pinned) => IsPinned = pinned;

    public void SwitchModel(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new DomainException("ModelId cannot be empty.");
        }

        ModelId = modelId.Trim();
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateMetadata(string metadataJson)
    {
        MetadataJson = string.IsNullOrWhiteSpace(metadataJson) ? "{}" : metadataJson.Trim();
        UpdatedAt = DateTime.UtcNow;
    }

    public void Archive()
    {
        Status = ConversationStatus.Archived;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SoftDelete()
    {
        Status = ConversationStatus.Deleted;
        UpdatedAt = DateTime.UtcNow;
    }

    public bool IsTransient() => Id == Guid.Empty;

    public void AddDomainEvent(IEvent @event)
    {
    }

    public void ClearDomainEvents()
    {
    }
}
