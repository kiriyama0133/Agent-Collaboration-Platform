namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL;

public class ConversationItem : Domain.Conversations.ConversationItem
{
    protected ConversationItem()
    {
    }

    public ConversationItem(
        Guid conversationId,
        int sequence,
        string role,
        string contentJson,
        Domain.Conversations.TokenUsage? usage = null,
        Guid? id = null)
    {
        Id = id.HasValue && id.Value != Guid.Empty ? id.Value : Guid.NewGuid();
        ConversationId = conversationId;
        Sequence = sequence;
        Role = role.Trim();
        ContentJson = string.IsNullOrWhiteSpace(contentJson) ? "{}" : contentJson.Trim();
        CreatedAt = DateTime.UtcNow;

        if (usage is not null)
        {
            InputTokens = usage.InputTokens;
            OutputTokens = usage.OutputTokens;
            CachedInputTokens = usage.CachedInputTokens;
            ReasoningTokens = usage.ReasoningTokens;
        }
    }
}
