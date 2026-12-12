using System.Text.Json;
using Maf.Application.Boundaries.Conversations;
using Maf.Application.Repositories;
using Maf.Domain.Conversations;
using Maf.Infrastructure.PersistenceLayer.Storage;
using Microsoft.Extensions.Logging;

namespace Maf.Infrastructure.PersistenceLayer;

/// <summary>
/// 把一轮对话（user + assistant，含 trace 步骤）落库：会话 upsert、条目、last_sequence 在同一个事务里，
/// 序列号由 SQL 在事务内按 MAX(seq) 递增分配，两边不各算一套。
/// 落库失败只记日志：模型回复已经流给用户了，不该因为写库把整轮变成错误。
/// </summary>
public sealed class ConversationTurnWriter(ILogger<ConversationTurnWriter> logger) : IConversationTurnWriter
{
    private const int TitleLength = 60;

    // 与历史格式保持一致：steps 里的 Kind/ToolName 等都要 camelCase，前端才能直接反序列化
    private static readonly JsonSerializerOptions ContentOptions = new(JsonSerializerDefaults.Web);

    private const string UpsertConversationSql = """
        INSERT INTO conversations
          (id, title, agent_id, user_id, tenant_id, model_id, last_sequence, metadata_json,
           status, is_pinned, created_at, updated_at)
        VALUES (?, ?, ?, NULL, NULL, ?, 0, '{}', 0, 0, ?, ?)
        ON CONFLICT(id) DO UPDATE SET
          title = CASE
            WHEN conversations.title IN ('New Conversation', 'Untitled', '') THEN excluded.title
            ELSE conversations.title
          END,
          updated_at = excluded.updated_at
        """;

    // seq 在事务内按 MAX 递增：即使有并发写，唯一索引 (conversation_id, seq) 也只会有一次赢
    private const string InsertItemSql = """
        INSERT INTO conversation_items
          (id, conversation_id, seq, role, content_json, created_at,
           input_tokens, output_tokens, cached_input_tokens, reasoning_tokens)
        SELECT ?, ?, COALESCE((SELECT MAX(seq) FROM conversation_items WHERE conversation_id = ?), 0) + 1,
               ?, ?, ?, ?, ?, ?, ?
        """;

    private const string SyncLastSequenceSql = """
        UPDATE conversations
        SET last_sequence = COALESCE((SELECT MAX(seq) FROM conversation_items WHERE conversation_id = ?), 0)
        WHERE id = ?
        """;

    public async Task PersistTurnAsync(ChatTurnRecord turn, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(turn);

        if (string.IsNullOrWhiteSpace(turn.UserText) && string.IsNullOrWhiteSpace(turn.AssistantText))
        {
            return;
        }

        try
        {
            var items = new List<TurnItem>();

            if (!string.IsNullOrWhiteSpace(turn.UserText))
            {
                // 图片只留元信息：字节进库会让每条历史消息都背着几百 KB 的 base64
                object userPayload = turn.Attachments is { Count: > 0 }
                    ? new
                    {
                        type = "message",
                        role = "user",
                        text = turn.UserText,
                        attachments = turn.Attachments.Select(attachment => new
                        {
                            attachment.Name,
                            attachment.MediaType,
                            attachment.Size
                        })
                    }
                    : new { type = "message", role = "user", text = turn.UserText };

                items.Add(new TurnItem("user", JsonSerializer.Serialize(userPayload, ContentOptions), null));
            }

            if (!string.IsNullOrWhiteSpace(turn.AssistantText) || turn.Steps is { Count: > 0 })
            {
                // 有 trace 就一并存：重开会话时步骤能原样回放
                object payload = turn.Steps is { Count: > 0 }
                    ? new { type = "message", role = "assistant", model = turn.ModelId, text = turn.AssistantText, steps = turn.Steps }
                    : new { type = "message", role = "assistant", model = turn.ModelId, text = turn.AssistantText };

                items.Add(new TurnItem("assistant", JsonSerializer.Serialize(payload, ContentOptions), turn.Usage));
            }

            // 会话行缺失时按本轮的真实归属补建；猜成默认值会让 agent 会话在下一轮被降级成 chat 策略
            var agentId = string.IsNullOrWhiteSpace(turn.AgentId) ? ConversationAgents.Default : turn.AgentId.Trim();
            var now = Sql.Value(DateTime.UtcNow);

            var commands = new List<SqlStatement>
            {
                new(
                    UpsertConversationSql,
                    Sql.Values(
                        turn.ConversationId,
                        BuildTitle(turn.UserText),
                        agentId,
                        turn.ModelId,
                        now,
                        now))
            };

            foreach (var item in items)
            {
                commands.Add(new SqlStatement(
                    InsertItemSql,
                    Sql.Values(
                        Guid.NewGuid(),
                        turn.ConversationId,
                        turn.ConversationId,
                        item.Role,
                        item.ContentJson,
                        now,
                        item.Usage?.InputTokens,
                        item.Usage?.OutputTokens,
                        item.Usage?.CachedInputTokens,
                        item.Usage?.ReasoningTokens)));
            }

            commands.Add(new SqlStatement(
                SyncLastSequenceSql,
                Sql.Values(turn.ConversationId, turn.ConversationId)));

            await SqliteStore.TransactionAsync(commands, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to persist chat turn for conversation {ConversationId}", turn.ConversationId);
        }
    }

    private static string BuildTitle(string userText)
    {
        var normalized = string.Join(' ', userText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length == 0) return "Untitled";
        return normalized.Length <= TitleLength ? normalized : string.Concat(normalized.AsSpan(0, TitleLength), "...");
    }

    private sealed record TurnItem(string Role, string ContentJson, TokenUsage? Usage);
}
