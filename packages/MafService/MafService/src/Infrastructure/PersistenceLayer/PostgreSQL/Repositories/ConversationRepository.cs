using MafService.Application.Repositories;
using MafService.Domain.Conversations;
using Microsoft.EntityFrameworkCore;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL.Repositories;

public sealed class ConversationRepository(GenocsContext context) : IConversationRepository
{
    private readonly GenocsContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<IConversation?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Conversations
            .Where(c => c.Id == id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task AddAsync(IConversation conversation, CancellationToken cancellationToken = default)
    {
        await _context.Conversations.AddAsync((Conversation)conversation, cancellationToken);
    }

    public Task UpdateAsync(IConversation conversation, CancellationToken cancellationToken = default)
    {
        _context.Conversations.Update((Conversation)conversation);
        return Task.CompletedTask;
    }
}
