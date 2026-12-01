using System.Data;
using Dapper;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Repositories;
using Microsoft.EntityFrameworkCore;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;

/// <summary>
/// Dapper-backed Read Repository for high-speed sliding-window queries (<c>IX_ConversationItems_Seq</c>)
/// and JSONB GIN content searches (<c>IX_ConversationItems_Content</c>).
/// Automatically falls back to EF Core LINQ when running against the InMemory provider in unit/acceptance tests.
/// </summary>
public sealed class DapperConversationReadRepository(GenocsContext context) : IConversationReadRepository
{
    private readonly GenocsContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<ConversationReadModel?> GetConversationByIdAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            var c = await _context.Conversations
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == conversationId, cancellationToken);

            return c == null
                ? null
                : new ConversationReadModel(
                    c.Id,
                    c.Title,
                    c.IsPinned,
                    c.AgentId,
                    c.UserId,
                    c.TenantId,
                    c.ModelId,
                    c.LastSequence,
                    c.MetadataJson,
                    (int)c.Status,
                    c.CreatedAt,
                    c.UpdatedAt);
        }

        const string sql = """
            SELECT
                "Id",
                "Title",
                "IsPinned",
                "AgentId",
                "UserId",
                "TenantId",
                "ModelId",
                "LastSequence",
                "MetadataJson",
                "Status",
                "CreatedAt",
                "UpdatedAt"
            FROM "Conversations"
            WHERE "Id" = @ConversationId
            LIMIT 1;
            """;

        var connection = _context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var command = new CommandDefinition(sql, new { ConversationId = conversationId }, cancellationToken: cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<ConversationReadModel>(command);
    }

    public async Task<IReadOnlyList<ConversationReadModel>> ListConversationsAsync(
        string? agentId = null,
        Guid? userId = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            var query = _context.Conversations.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(agentId))
            {
                query = query.Where(x => x.AgentId == agentId);
            }

            if (userId.HasValue)
            {
                query = query.Where(x => x.UserId == userId.Value);
            }

            return await query
                .OrderByDescending(x => x.IsPinned)
                .ThenByDescending(x => x.UpdatedAt)
                .Take(limit)
                .Select(c => new ConversationReadModel(
                    c.Id,
                    c.Title,
                    c.IsPinned,
                    c.AgentId,
                    c.UserId,
                    c.TenantId,
                    c.ModelId,
                    c.LastSequence,
                    c.MetadataJson,
                    (int)c.Status,
                    c.CreatedAt,
                    c.UpdatedAt))
                .ToListAsync(cancellationToken);
        }

        const string sql = """
            SELECT
                "Id",
                "Title",
                "IsPinned",
                "AgentId",
                "UserId",
                "TenantId",
                "ModelId",
                "LastSequence",
                "MetadataJson",
                "Status",
                "CreatedAt",
                "UpdatedAt"
            FROM "Conversations"
            WHERE (@AgentId IS NULL OR "AgentId" = @AgentId)
              AND (@UserId IS NULL OR "UserId" = @UserId)
              AND "Status" <> 2
            ORDER BY "IsPinned" DESC, "UpdatedAt" DESC
            LIMIT @Limit;
            """;

        var connection = _context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var command = new CommandDefinition(
            sql,
            new { AgentId = agentId, UserId = userId, Limit = limit },
            cancellationToken: cancellationToken);

        var rows = await connection.QueryAsync<ConversationReadModel>(command);
        return rows.AsList();
    }

    public async Task<IReadOnlyList<ConversationItemReadModel>> GetSlidingWindowItemsAsync(
        Guid conversationId,
        int limit = 50,
        int? beforeSequence = null,
        string? searchKeyword = null,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            var query = _context.ConversationItems
                .AsNoTracking()
                .Where(x => x.ConversationId == conversationId);

            if (beforeSequence.HasValue)
            {
                query = query.Where(x => x.Sequence < beforeSequence.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchKeyword))
            {
                query = query.Where(x => x.ContentJson.Contains(searchKeyword));
            }

            var itemsDesc = await query
                .OrderByDescending(x => x.Sequence)
                .Take(limit)
                .Select(i => new ConversationItemReadModel(
                    i.Id,
                    i.ConversationId,
                    i.Sequence,
                    i.Role,
                    i.ContentJson,
                    i.CreatedAt,
                    i.InputTokens,
                    i.OutputTokens,
                    i.CachedInputTokens,
                    i.ReasoningTokens))
                .ToListAsync(cancellationToken);

            itemsDesc.Reverse();
            return itemsDesc;
        }

        // Uses composite index IX_ConversationItems_Seq ("ConversationId", "Sequence" DESC)
        // and optional JSONB search on "ContentJson"
        const string sql = """
            SELECT
                "Id",
                "ConversationId",
                "Sequence",
                "Role",
                "ContentJson",
                "CreatedAt",
                "InputTokens",
                "OutputTokens",
                "CachedInputTokens",
                "ReasoningTokens"
            FROM "ConversationItems"
            WHERE "ConversationId" = @ConversationId
              AND (@BeforeSequence IS NULL OR "Sequence" < @BeforeSequence)
              AND (@SearchPattern IS NULL OR "ContentJson"::text ILIKE @SearchPattern)
            ORDER BY "Sequence" DESC
            LIMIT @Limit;
            """;

        var connection = _context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        string? searchPattern = string.IsNullOrWhiteSpace(searchKeyword)
            ? null
            : $"%{searchKeyword.Trim()}%";

        var command = new CommandDefinition(
            sql,
            new
            {
                ConversationId = conversationId,
                BeforeSequence = beforeSequence,
                SearchPattern = searchPattern,
                Limit = limit
            },
            cancellationToken: cancellationToken);

        var list = (await connection.QueryAsync<ConversationItemReadModel>(command)).AsList();

        // Return in chronological order (Sequence ASC) after fetching the top-N latest items via Sequence DESC index
        list.Reverse();
        return list;
    }
}
