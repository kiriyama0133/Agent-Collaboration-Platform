using Maf.Chat.Domain;

namespace Maf.Chat.Application;

public interface IConversationStore
{
    Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConversationReadModel>> ListAsync(int limit = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConversationItemReadModel>> GetMessagesAsync(Guid conversationId, int limit = 40, CancellationToken cancellationToken = default);
    Task InsertAsync(Conversation conversation, CancellationToken cancellationToken = default);
    Task<bool> UpdateTitleAsync(Guid id, string title, bool onlyIfEmptySequence = false, CancellationToken cancellationToken = default);
    Task<bool> UpdatePinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken = default);
    Task<bool> SoftDeleteAsync(Guid id, DateTime updatedAt, CancellationToken cancellationToken = default);
    Task PersistTurnAsync(ChatTurnPersistRecord turn, CancellationToken cancellationToken = default);
    string? ReadSetting(string key) => null;
    void WriteSetting(string key, string valueJson) { }
}

public interface IAiSettings
{
    AiConfig Current { get; }
    AiConfig Update(string? endpoint, string? apiKey, string? modelId, TimeSpan? timeout);
}

public interface ISearchSettings
{
    SearchConfig Current { get; }
    bool IsUsable { get; }
    SearchConfig Update(string? providerId, string? apiKey, string? endpoint, int maxResults);
}

public sealed class ConversationService(IConversationStore store, IAiSettings aiSettings)
{
    public Task<IReadOnlyList<ConversationReadModel>> ListAsync(int? limit, CancellationToken cancellationToken = default)
        => store.ListAsync(Math.Clamp(limit ?? 50, 1, 200), cancellationToken);

    public Task<IReadOnlyList<ConversationItemReadModel>> GetMessagesAsync(Guid conversationId, int? limit, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        return store.GetMessagesAsync(conversationId, Math.Clamp(limit ?? 40, 1, 200), cancellationToken);
    }

    public async Task<Conversation> CreateAsync(string? title, string? modelId, CancellationToken cancellationToken = default)
    {
        var resolvedModel = string.IsNullOrWhiteSpace(modelId) ? aiSettings.Current.ModelId : modelId;
        var conversation = Conversation.Create(title, resolvedModel);
        await store.InsertAsync(conversation, cancellationToken);
        return conversation;
    }

    public async Task<Conversation> RenameAsync(Guid conversationId, string? title, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        var conversation = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        conversation.Rename(title);
        await store.UpdateTitleAsync(conversation.Id, conversation.Title, onlyIfEmptySequence: false, cancellationToken);
        return conversation;
    }

    public async Task<Conversation> SetPinnedAsync(Guid conversationId, bool pinned, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        var conversation = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        conversation.SetPinned(pinned);
        await store.UpdatePinnedAsync(conversation.Id, conversation.IsPinned, cancellationToken);
        return conversation;
    }

    public async Task DeleteAsync(Guid conversationId, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        var conversation = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        conversation.SoftDelete();
        await store.SoftDeleteAsync(conversation.Id, conversation.UpdatedAt, cancellationToken);
    }

    public async Task<PreparedChatTurn> PrepareTurnAsync(
        Guid conversationId,
        string? prompt,
        int? historyWindow,
        IReadOnlyList<ChatAttachment?>? rawAttachments,
        CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");

        var window = Math.Clamp(historyWindow ?? 40, 1, 200);
        var attachments = ChatAttachment.ValidateList(rawAttachments);
        var cleanPrompt = (prompt ?? string.Empty).Trim();
        if (cleanPrompt.Length == 0 && attachments.Count == 0)
        {
            throw new InputValidationException("提问内容不能为空");
        }

        var conversation = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        if (conversation.LastSequence == 0)
        {
            var derivedTitle = cleanPrompt.Length > 0 ? DeriveTitle(cleanPrompt) : DeriveTitle(attachments[0].Name);
            conversation.Rename(derivedTitle);
            await store.UpdateTitleAsync(conversation.Id, conversation.Title, onlyIfEmptySequence: true, cancellationToken);
        }

        var history = await store.GetMessagesAsync(conversationId, window, cancellationToken);
        var messages = BuildHistoryMessages(history);
        messages.Add(new ChatTurnMessage("user", cleanPrompt, attachments));

        return new PreparedChatTurn(conversation.Id, conversation.Title, aiSettings.Current.ModelId, messages);
    }

    private const int MaxHistoricalImageTurns = 3;

    private static List<ChatTurnMessage> BuildHistoryMessages(IReadOnlyList<ConversationItemReadModel> history)
    {
        var parsed = history
            .Select(item => (
                item.Role,
                Text: ConversationContent.ExtractText(item.ContentJson),
                Attachments: ConversationContent.ExtractAttachments(item.ContentJson)))
            .ToList();

        var remainingImageTurns = MaxHistoricalImageTurns;
        var result = new List<ChatTurnMessage>(parsed.Count);
        for (var i = parsed.Count - 1; i >= 0; i--)
        {
            var entry = parsed[i];
            IReadOnlyList<ChatAttachment>? keptAttachments = null;
            if (entry.Attachments.Count > 0 && remainingImageTurns > 0)
            {
                keptAttachments = entry.Attachments;
                remainingImageTurns--;
            }

            var fallbackText = string.IsNullOrWhiteSpace(entry.Text) && keptAttachments is null && entry.Attachments.Count > 0
                ? $"[历史附图：{string.Join(", ", entry.Attachments.Select(a => a.Name))}]"
                : entry.Text;

            result.Add(new ChatTurnMessage(entry.Role, fallbackText, keptAttachments));
        }

        result.Reverse();
        return result;
    }

    public static string DeriveTitle(string prompt)
    {
        var normalized = string.Join(' ', prompt.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length == 0) return "Untitled";
        return normalized.Length <= 60 ? normalized : string.Concat(normalized.AsSpan(0, 60), "…");
    }
}
