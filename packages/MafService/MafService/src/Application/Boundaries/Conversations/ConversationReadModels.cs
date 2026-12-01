namespace MafService.Application.Boundaries.Conversations;

public sealed record ConversationReadModel(
    Guid Id,
    string Title,
    bool IsPinned,
    string AgentId,
    Guid? UserId,
    Guid? TenantId,
    string ModelId,
    int LastSequence,
    string MetadataJson,
    int Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ConversationItemReadModel(
    Guid Id,
    Guid ConversationId,
    int Sequence,
    string Role,
    string ContentJson,
    DateTime CreatedAt,
    int? InputTokens,
    int? OutputTokens,
    int? CachedInputTokens,
    int? ReasoningTokens);
