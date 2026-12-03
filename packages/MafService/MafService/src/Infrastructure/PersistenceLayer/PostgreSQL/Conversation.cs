using MafService.Domain.Conversations;

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public class Conversation : Domain.Conversations.Conversation
{
    protected Conversation()
    {
    }

    public Conversation(
        string title,
        string agentId,
        string modelId,
        Guid? userId = null,
        Guid? tenantId = null,
        string? metadataJson = null,
        Guid? id = null)
    {
        var now = DateTime.UtcNow;
        Id = id.HasValue && id.Value != Guid.Empty ? id.Value : Guid.NewGuid();
        Title = string.IsNullOrWhiteSpace(title) ? "New Conversation" : title.Trim();
        AgentId = string.IsNullOrWhiteSpace(agentId) ? ConversationAgents.Default : agentId.Trim();
        ModelId = string.IsNullOrWhiteSpace(modelId) ? "default" : modelId.Trim();
        UserId = userId;
        TenantId = tenantId;
        LastSequence = 0;
        MetadataJson = string.IsNullOrWhiteSpace(metadataJson) ? "{}" : metadataJson.Trim();
        Status = ConversationStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }
}
