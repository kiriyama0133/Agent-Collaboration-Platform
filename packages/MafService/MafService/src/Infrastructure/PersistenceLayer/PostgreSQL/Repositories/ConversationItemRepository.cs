using MafService.Application.Repositories;
using MafService.Domain.Conversations;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;

public sealed class ConversationItemRepository(GenocsContext context) : IConversationItemRepository
{
    private readonly GenocsContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task AddAsync(IConversationItem item, CancellationToken cancellationToken = default)
    {
        await _context.ConversationItems.AddAsync((ConversationItem)item, cancellationToken);
    }
}
