using MafService.Domain.Conversations;

namespace MafService.Domain;

/// <summary>
/// The <c>IEntityFactory</c> interface defines a contract for creating instances of domain entities.
/// </summary>
public interface IEntityFactory
{
    IConversation NewConversation(
        string title,
        string agentId,
        string modelId,
        Guid? userId = null,
        Guid? tenantId = null,
        string? metadataJson = null,
        Guid? id = null);

    IConversationItem NewConversationItem(
        Guid conversationId,
        int sequence,
        string role,
        string contentJson,
        TokenUsage? usage = null,
        Guid? id = null);
}
