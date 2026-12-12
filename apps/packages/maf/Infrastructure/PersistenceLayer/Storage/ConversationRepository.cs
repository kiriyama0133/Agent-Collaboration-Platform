using System.Text.Json;
using Maf.Application.Repositories;
using Maf.Domain.Conversations;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// 写侧。聚合已经是完整行，改完直接整行写回，没有变更跟踪。
/// </summary>
public sealed class ConversationRepository : IConversationRepository
{
    public async Task<IConversation?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var rows = await SqliteStore.QueryAsync(
            $"SELECT {ConversationColumns.Conversation} FROM conversations WHERE id = ?",
            Sql.Values(id),
            cancellationToken);

        return rows.Length == 0 ? null : rows[0].Deserialize<ConversationRow>(StorageJson.Options)?.ToDomain();
    }

    public Task AddAsync(IConversation conversation, CancellationToken cancellationToken = default)
        => SqliteStore.ExecuteAsync(
            """
            INSERT INTO conversations
              (id, title, agent_id, user_id, tenant_id, model_id, last_sequence, metadata_json,
               status, is_pinned, created_at, updated_at)
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            """,
            Sql.Values(
                conversation.Id,
                conversation.Title,
                conversation.AgentId,
                conversation.UserId,
                conversation.TenantId,
                conversation.ModelId,
                conversation.LastSequence,
                conversation.MetadataJson,
                conversation.Status,
                conversation.IsPinned,
                conversation.CreatedAt,
                conversation.UpdatedAt),
            cancellationToken);

    public Task UpdateAsync(IConversation conversation, CancellationToken cancellationToken = default)
        => SqliteStore.ExecuteAsync(
            """
            UPDATE conversations
            SET title = ?, agent_id = ?, user_id = ?, tenant_id = ?, model_id = ?, last_sequence = ?,
                metadata_json = ?, status = ?, is_pinned = ?, created_at = ?, updated_at = ?
            WHERE id = ?
            """,
            Sql.Values(
                conversation.Title,
                conversation.AgentId,
                conversation.UserId,
                conversation.TenantId,
                conversation.ModelId,
                conversation.LastSequence,
                conversation.MetadataJson,
                conversation.Status,
                conversation.IsPinned,
                conversation.CreatedAt,
                conversation.UpdatedAt,
                conversation.Id),
            cancellationToken);
}
