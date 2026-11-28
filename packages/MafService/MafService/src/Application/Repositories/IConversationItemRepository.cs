using MafService.Domain.Conversations;

namespace MafService.Application.Repositories;

/// <summary>
/// Write repository for the <see cref="IConversationItem"/> aggregate root (backed by EF Core).
/// </summary>
public interface IConversationItemRepository
{
    Task AddAsync(IConversationItem item, CancellationToken cancellationToken = default);
}
