using MafService.Domain;
using MafService.Domain.Conversations;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public sealed class EntityFactory : IEntityFactory
{
    public IConversation NewConversation(
        string title,
        string agentId,
        string modelId,
        Guid? userId = null,
        Guid? tenantId = null,
        string? metadataJson = null,
        Guid? id = null)
        => new Conversation(title, agentId, modelId, userId, tenantId, metadataJson, id);

    public IConversationItem NewConversationItem(
        Guid conversationId,
        int sequence,
        string role,
        string contentJson,
        TokenUsage? usage = null,
        Guid? id = null)
        => new ConversationItem(conversationId, sequence, role, contentJson, usage, id);
}
