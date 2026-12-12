using Maf.Application.Boundaries.Conversations;
using Maf.Domain.Conversations;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// 查询行的反序列化形状。列在 SQL 里起 camelCase 别名，所以这里不需要列名映射；
/// 时间是 unix 毫秒、布尔是 0/1——SQLite 没有这两种类型。
/// </summary>
internal sealed record ConversationRow(
    Guid Id,
    string Title,
    long IsPinned,
    string AgentId,
    string? UserId,
    string? TenantId,
    string ModelId,
    long LastSequence,
    string MetadataJson,
    long Status,
    long CreatedAtMs,
    long UpdatedAtMs)
{
    public Conversation ToDomain() => new(
        Id,
        Title,
        AgentId,
        ModelId,
        Sql.GuidOrNull(UserId),
        Sql.GuidOrNull(TenantId),
        (int)LastSequence,
        MetadataJson,
        (ConversationStatus)Status,
        IsPinned != 0,
        Sql.FromMilliseconds(CreatedAtMs),
        Sql.FromMilliseconds(UpdatedAtMs));
}

internal sealed record ConversationItemRow(
    Guid Id,
    Guid ConversationId,
    long Sequence,
    string Role,
    string ContentJson,
    long CreatedAtMs,
    long? InputTokens,
    long? OutputTokens,
    long? CachedInputTokens,
    long? ReasoningTokens)
{
    public ConversationItemReadModel ToReadModel() => new(
        Id,
        ConversationId,
        (int)Sequence,
        Role,
        ContentJson,
        Sql.FromMilliseconds(CreatedAtMs),
        (int?)InputTokens,
        (int?)OutputTokens,
        (int?)CachedInputTokens,
        (int?)ReasoningTokens);
}

/// <summary>两条查询共用的列投影：别名与上面的 record 一一对应</summary>
internal static class ConversationColumns
{
    public const string Conversation = """
        id, title, is_pinned AS isPinned, agent_id AS agentId, user_id AS userId,
        tenant_id AS tenantId, model_id AS modelId, last_sequence AS lastSequence,
        metadata_json AS metadataJson, status, created_at AS createdAtMs, updated_at AS updatedAtMs
        """;

    public const string Item = """
        id, conversation_id AS conversationId, seq AS sequence, role, content_json AS contentJson,
        created_at AS createdAtMs, input_tokens AS inputTokens, output_tokens AS outputTokens,
        cached_input_tokens AS cachedInputTokens, reasoning_tokens AS reasoningTokens
        """;
}
