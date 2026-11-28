using MafService.Domain.Conversations;

namespace MafService.Application.Repositories;

/// <summary>
/// Write repository for the <see cref="IConversation"/> aggregate root (backed by EF Core).
/// </summary>
public interface IConversationRepository
{
    Task<IConversation?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(IConversation conversation, CancellationToken cancellationToken = default);
    Task UpdateAsync(IConversation conversation, CancellationToken cancellationToken = default);
}
