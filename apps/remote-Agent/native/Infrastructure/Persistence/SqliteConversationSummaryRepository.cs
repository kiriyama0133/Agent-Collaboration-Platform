using Maf.Agent.Application;
using Microsoft.Data.Sqlite;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// SQLite 会话持久摘要仓储实现：
/// - 每会话至多一条记录（<c>session_id UNIQUE</c>）
/// - 原子事务写入与基于 <c>version</c> 的乐观并发控制
/// - 保证 <c>through_sequence</c> 单调不减，永不修改原始 <c>conversation_items</c>
/// </summary>
public sealed class SqliteConversationSummaryRepository(SqliteSessionStore store) : IConversationSummaryRepository
{
    private const int SqliteConstraintErrorCode = 19;

    public async Task<ConversationSummaryDto?> LoadAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty) return null;

        await using var conn = await store.OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, session_id, content, through_sequence, version,
                   model_id, estimated_tokens, created_at, updated_at
            FROM conversation_summaries
            WHERE session_id = @sid
            LIMIT 1
            """;
        cmd.Parameters.AddWithValue("@sid", sessionId.ToString("D"));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;

        return new ConversationSummaryDto(
            Id: Guid.Parse(reader.GetString(0)),
            SessionId: Guid.Parse(reader.GetString(1)),
            Content: reader.GetString(2),
            ThroughSequence: reader.GetInt64(3),
            Version: (int)reader.GetInt64(4),
            ModelId: reader.IsDBNull(5) ? null : reader.GetString(5),
            EstimatedTokens: reader.IsDBNull(6) ? null : (int)reader.GetInt64(6),
            CreatedAt: FromUnixMs(reader.GetInt64(7)),
            UpdatedAt: FromUnixMs(reader.GetInt64(8)));
    }

    public async Task<ConversationSummaryDto> SaveAsync(
        ConversationSummaryDto summary,
        int expectedVersion,
        CancellationToken cancellationToken)
    {
        if (summary.SessionId == Guid.Empty)
        {
            throw new ArgumentException("SessionId 不能为空", nameof(summary));
        }
        if (string.IsNullOrWhiteSpace(summary.Content))
        {
            throw new ArgumentException("摘要内容不能为空", nameof(summary));
        }
        if (summary.ThroughSequence <= 0)
        {
            throw new ArgumentException("ThroughSequence 必须大于 0", nameof(summary));
        }

        await using var conn = await store.OpenConnectionAsync(cancellationToken);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var createdAt = summary.CreatedAt == default ? now : summary.CreatedAt;
        var updatedAt = summary.UpdatedAt == default ? now : summary.UpdatedAt;

        if (expectedVersion == 0)
        {
            var id = summary.Id == Guid.Empty ? Guid.NewGuid() : summary.Id;
            const int initialVersion = 1;

            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO conversation_summaries
                      (id, session_id, content, through_sequence, version, model_id, estimated_tokens, created_at, updated_at)
                    VALUES
                      (@id, @sid, @content, @throughSeq, @version, @modelId, @estTokens, @createdAt, @updatedAt)
                    """;
                cmd.Parameters.AddWithValue("@id", id.ToString("D"));
                cmd.Parameters.AddWithValue("@sid", summary.SessionId.ToString("D"));
                cmd.Parameters.AddWithValue("@content", summary.Content);
                cmd.Parameters.AddWithValue("@throughSeq", summary.ThroughSequence);
                cmd.Parameters.AddWithValue("@version", initialVersion);
                cmd.Parameters.AddWithValue("@modelId", (object?)summary.ModelId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@estTokens", (object?)summary.EstimatedTokens ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@createdAt", ToUnixMs(createdAt));
                cmd.Parameters.AddWithValue("@updatedAt", ToUnixMs(updatedAt));
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteConstraintErrorCode)
            {
                throw new ConcurrencyConflictException(
                    $"会话 {summary.SessionId} 的摘要已被并发创建，拒绝覆盖。");
            }

            await tx.CommitAsync(cancellationToken);
            return summary with
            {
                Id = id,
                Version = initialVersion,
                CreatedAt = createdAt,
                UpdatedAt = updatedAt
            };
        }

        var nextVersion = expectedVersion + 1;
        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE conversation_summaries
                SET content = @content,
                    through_sequence = @throughSeq,
                    version = @nextVersion,
                    model_id = @modelId,
                    estimated_tokens = @estTokens,
                    updated_at = @updatedAt
                WHERE session_id = @sid
                  AND version = @expectedVersion
                  AND through_sequence <= @throughSeq
                """;
            cmd.Parameters.AddWithValue("@content", summary.Content);
            cmd.Parameters.AddWithValue("@throughSeq", summary.ThroughSequence);
            cmd.Parameters.AddWithValue("@nextVersion", nextVersion);
            cmd.Parameters.AddWithValue("@modelId", (object?)summary.ModelId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@estTokens", (object?)summary.EstimatedTokens ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@updatedAt", ToUnixMs(updatedAt));
            cmd.Parameters.AddWithValue("@sid", summary.SessionId.ToString("D"));
            cmd.Parameters.AddWithValue("@expectedVersion", expectedVersion);

            var affected = await cmd.ExecuteNonQueryAsync(cancellationToken);
            if (affected != 1)
            {
                throw new ConcurrencyConflictException(
                    $"会话 {summary.SessionId} 摘要乐观锁冲突（期望版本 {expectedVersion}，目标序号 {summary.ThroughSequence}）。");
            }
        }

        await tx.CommitAsync(cancellationToken);
        return summary with
        {
            Version = nextVersion,
            UpdatedAt = updatedAt
        };
    }

    public async Task DeleteAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty) return;

        await using var conn = await store.OpenConnectionAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM conversation_summaries WHERE session_id = @sid";
        cmd.Parameters.AddWithValue("@sid", sessionId.ToString("D"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static long ToUnixMs(DateTime utc)
        => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    private static DateTime FromUnixMs(long ms)
        => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
}
