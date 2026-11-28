using MafService.Application.Boundaries.Conversations;

namespace MafService.Application.Repositories;

/// <summary>
/// High-performance Read repository for Conversations and ConversationItems (backed by Dapper + PostgreSQL B-Tree/GIN indexes).
/// </summary>
public interface IConversationReadRepository
{
    Task<ConversationReadModel?> GetConversationByIdAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConversationReadModel>> ListConversationsAsync(
        string? agentId = null,
        Guid? userId = null,
        int limit = 50,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fast sliding-window query using composite index <c>IX_ConversationItems_Seq ("ConversationId", "Sequence" DESC)</c>.
    /// </summary>
    Task<IReadOnlyList<ConversationItemReadModel>> GetSlidingWindowItemsAsync(
        Guid conversationId,
        int limit = 50,
        int? beforeSequence = null,
        string? searchKeyword = null,
        CancellationToken cancellationToken = default);
}
