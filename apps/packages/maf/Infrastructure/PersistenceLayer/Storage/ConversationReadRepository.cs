using System.Text.Json;
using Maf.Application.Boundaries.Conversations;
using Maf.Application.Repositories;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// 读侧。排序、过滤、滑窗都交给 SQL——索引建在库里，把全部行拉过来再筛没有意义。
/// </summary>
public sealed class ConversationReadRepository : IConversationReadRepository
{
    private const int DeletedStatus = 2;

    public async Task<ConversationReadModel?> GetConversationByIdAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var rows = await SqliteStore.QueryAsync(
            $"SELECT {ConversationColumns.Conversation} FROM conversations WHERE id = ?",
            Sql.Values(conversationId),
            cancellationToken);

        return rows.Length == 0 ? null : ToReadModel(rows[0]);
    }

    public async Task<IReadOnlyList<ConversationReadModel>> ListConversationsAsync(
        string? agentId = null,
        Guid? userId = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var where = new List<string> { "status != ?" };
        var parameters = new List<object?> { DeletedStatus };

        if (!string.IsNullOrWhiteSpace(agentId))
        {
            where.Add("agent_id = ?");
            parameters.Add(agentId.Trim());
        }

        if (userId is { } owner)
        {
            where.Add("user_id = ?");
            parameters.Add(Sql.Value(owner));
        }

        parameters.Add(limit <= 0 ? 50 : limit);

        var rows = await SqliteStore.QueryAsync(
            $"""
             SELECT {ConversationColumns.Conversation} FROM conversations
             WHERE {string.Join(" AND ", where)}
             ORDER BY is_pinned DESC, updated_at DESC
             LIMIT ?
             """,
            parameters.ToArray(),
            cancellationToken);

        return rows.Select(ToReadModel).ToList();
    }

    public async Task<IReadOnlyList<ConversationItemReadModel>> GetSlidingWindowItemsAsync(
        Guid conversationId,
        int limit = 50,
        int? beforeSequence = null,
        string? searchKeyword = null,
        CancellationToken cancellationToken = default)
    {
        var where = new List<string> { "conversation_id = ?" };
        var parameters = new List<object?> { Sql.Value(conversationId) };

        if (beforeSequence is { } sequence)
        {
            where.Add("seq < ?");
            parameters.Add(sequence);
        }

        if (!string.IsNullOrWhiteSpace(searchKeyword))
        {
            // 内容里的关键字用 LIKE；转义交给 SQLite 的 ESCAPE，避免用户输入里的 % 被当通配符
            where.Add("content_json LIKE ? ESCAPE '\\'");
            parameters.Add($"%{EscapeLike(searchKeyword.Trim())}%");
        }

        parameters.Add(limit <= 0 ? 50 : limit);

        // 取最新 N 条再反转：滑窗要的是靠近末尾的一段
        var rows = await SqliteStore.QueryAsync(
            $"""
             SELECT {ConversationColumns.Item} FROM conversation_items
             WHERE {string.Join(" AND ", where)}
             ORDER BY seq DESC
             LIMIT ?
             """,
            parameters.ToArray(),
            cancellationToken);

        var items = rows
            .Select(row => row.Deserialize<ConversationItemRow>(StorageJson.Options)?.ToReadModel())
            .OfType<ConversationItemReadModel>()
            .ToList();

        items.Reverse();
        return items;
    }

    private static ConversationReadModel ToReadModel(JsonElement row)
    {
        var value = row.Deserialize<ConversationRow>(StorageJson.Options)
            ?? throw new InvalidOperationException("conversations 行无法解析");

        return new ConversationReadModel(
            value.Id,
            value.Title,
            value.IsPinned != 0,
            value.AgentId,
            Sql.GuidOrNull(value.UserId),
            Sql.GuidOrNull(value.TenantId),
            value.ModelId,
            (int)value.LastSequence,
            value.MetadataJson,
            (int)value.Status,
            Sql.FromMilliseconds(value.CreatedAtMs),
            Sql.FromMilliseconds(value.UpdatedAtMs));
    }

    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
