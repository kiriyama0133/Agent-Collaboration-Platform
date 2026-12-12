using Maf.Application.Repositories;
using Maf.Domain.Conversations;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

public sealed class ConversationItemRepository : IConversationItemRepository
{
    public Task AddAsync(IConversationItem item, CancellationToken cancellationToken = default)
        => SqliteStore.ExecuteAsync(
            """
            INSERT INTO conversation_items
              (id, conversation_id, seq, role, content_json, created_at,
               input_tokens, output_tokens, cached_input_tokens, reasoning_tokens)
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
            """,
            Sql.Values(
                item.Id,
                item.ConversationId,
                item.Sequence,
                item.Role,
                item.ContentJson,
                item.CreatedAt,
                item.InputTokens,
                item.OutputTokens,
                item.CachedInputTokens,
                item.ReasoningTokens),
            cancellationToken);
}
