using Genocs.Common.Domain.Entities;

namespace MafService.Domain.Conversations;

/// <summary>
/// Aggregate root interface for an Agent Conversation session.
/// </summary>
public interface IConversation : IAggregateRoot<Guid>
{
    string Title { get; }
    string AgentId { get; }
    Guid? UserId { get; }
    Guid? TenantId { get; }
    string ModelId { get; }
    int LastSequence { get; }
    string MetadataJson { get; }
    ConversationStatus Status { get; }
    bool IsPinned { get; }
    DateTime CreatedAt { get; }
    DateTime UpdatedAt { get; }

    int NextSequence();
    void UpdateTitle(string title);
    void SetPinned(bool pinned);
    void SwitchModel(string modelId);
    void UpdateMetadata(string metadataJson);
    void Archive();
    void SoftDelete();
}
