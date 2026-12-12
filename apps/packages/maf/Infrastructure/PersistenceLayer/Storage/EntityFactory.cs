using Maf.Domain;
using Maf.Domain.Conversations;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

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
    {
        var now = DateTime.UtcNow;

        return new Conversation(
            id is { } value && value != Guid.Empty ? value : Guid.NewGuid(),
            string.IsNullOrWhiteSpace(title) ? "New Conversation" : title.Trim(),
            string.IsNullOrWhiteSpace(agentId) ? ConversationAgents.Default : agentId.Trim(),
            string.IsNullOrWhiteSpace(modelId) ? "default" : modelId.Trim(),
            userId,
            tenantId,
            0,
            string.IsNullOrWhiteSpace(metadataJson) ? "{}" : metadataJson.Trim(),
            ConversationStatus.Active,
            false,
            now,
            now);
    }

    public IConversationItem NewConversationItem(
        Guid conversationId,
        int sequence,
        string role,
        string contentJson,
        TokenUsage? usage = null,
        Guid? id = null)
        => new ConversationItem(conversationId, sequence, role, contentJson, usage, id);
}
