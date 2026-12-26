using Maf.Agent.Domain;

namespace Maf.Agent.Application;

public interface ISessionStore
{
    Task<AgentSession?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SessionReadModel>> ListAsync(string? projectId, int limit = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SessionItemReadModel>> GetMessagesAsync(Guid conversationId, int limit = 40, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SessionItemReadModel>> GetMessagesAfterSequenceAsync(Guid conversationId, long afterSequence, CancellationToken cancellationToken = default)
        => GetMessagesAsync(conversationId, 200, cancellationToken);
    Task InsertAsync(AgentSession session, CancellationToken cancellationToken = default);
    Task<bool> UpdateTitleAsync(Guid id, string title, bool onlyIfEmptySequence = false, CancellationToken cancellationToken = default);
    Task<bool> UpdatePinnedAsync(Guid id, bool isPinned, CancellationToken cancellationToken = default);
    Task<bool> SoftDeleteAsync(Guid id, DateTime updatedAt, CancellationToken cancellationToken = default);
    Task PersistTurnAsync(AgentTurnPersistRecord turn, CancellationToken cancellationToken = default);
    Task<string?> GetStudyStateJsonAsync(Guid conversationId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    Task SaveStudyStateJsonAsync(Guid conversationId, string stateJson, CancellationToken cancellationToken = default) => Task.CompletedTask;
    Task<string?> GetInterviewStateJsonAsync(Guid conversationId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    Task SaveInterviewStateJsonAsync(Guid conversationId, string stateJson, CancellationToken cancellationToken = default) => Task.CompletedTask;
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

public sealed class SessionService(
    ISessionStore store,
    IAiSettings aiSettings,
    Func<string, IReadOnlyList<ChatAttachment>>? extractAttachments = null,
    IConversationSummaryRepository? summaryRepository = null)
{
    public Task<IReadOnlyList<SessionReadModel>> ListAsync(string? projectId, int? limit, CancellationToken cancellationToken = default)
        => store.ListAsync(projectId, Math.Clamp(limit ?? 50, 1, 200), cancellationToken);

    public Task<IReadOnlyList<SessionItemReadModel>> GetMessagesAsync(Guid conversationId, int? limit, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        return store.GetMessagesAsync(conversationId, Math.Clamp(limit ?? 40, 1, 200), cancellationToken);
    }

    public async Task<AgentSession> CreateAsync(string? projectId, string? title, string? modelId, CancellationToken cancellationToken = default)
    {
        var resolvedModel = string.IsNullOrWhiteSpace(modelId) ? aiSettings.Current.ModelId : modelId;
        var session = AgentSession.Create(projectId, title, resolvedModel);
        await store.InsertAsync(session, cancellationToken);
        return session;
    }

    public async Task<AgentSession> RenameAsync(Guid conversationId, string? title, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        var session = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        session.Rename(title);
        await store.UpdateTitleAsync(session.Id, session.Title, onlyIfEmptySequence: false, cancellationToken);
        return session;
    }

    public async Task<AgentSession> SetPinnedAsync(Guid conversationId, bool pinned, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        var session = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        session.SetPinned(pinned);
        await store.UpdatePinnedAsync(session.Id, session.IsPinned, cancellationToken);
        return session;
    }

    public async Task DeleteAsync(Guid conversationId, CancellationToken cancellationToken = default)
    {
        if (conversationId == Guid.Empty) throw new InputValidationException("conversationId 不能为空");
        var session = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        session.SoftDelete();
        await store.SoftDeleteAsync(session.Id, session.UpdatedAt, cancellationToken);
        if (summaryRepository is not null)
        {
            await summaryRepository.DeleteAsync(session.Id, cancellationToken);
        }
    }

    public async Task<PreparedAgentTurn> PrepareTurnAsync(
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

        var session = await store.GetAsync(conversationId, cancellationToken)
            ?? throw new NotFoundException($"会话 {conversationId} 不存在");

        if (session.LastSequence == 0)
        {
            var derivedTitle = cleanPrompt.Length > 0 ? DeriveTitle(cleanPrompt) : DeriveTitle(attachments[0].Name);
            session.Rename(derivedTitle);
            await store.UpdateTitleAsync(session.Id, session.Title, onlyIfEmptySequence: true, cancellationToken);
        }

        var history = await store.GetMessagesAsync(conversationId, window, cancellationToken);
        var messages = BuildHistoryMessages(history);
        messages.Add(new TurnMessage("user", cleanPrompt, attachments));

        return new PreparedAgentTurn(session.Id, session.ProjectId, session.Title, aiSettings.Current.ModelId, messages);
    }

    private const int MaxHistoricalImageTurns = 3;

    internal List<TurnMessage> BuildHistoryMessages(IReadOnlyList<SessionItemReadModel> history)
    {
        var parsed = history
            .Select(item => (
                item.Sequence,
                item.Role,
                Text: SessionContent.ExtractText(item.ContentJson),
                Attachments: extractAttachments?.Invoke(item.ContentJson) ?? []))
            .ToList();

        var remainingImageTurns = MaxHistoricalImageTurns;
        var result = new List<TurnMessage>(parsed.Count);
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

            result.Add(new TurnMessage(entry.Role, fallbackText, keptAttachments, Sequence: entry.Sequence));
        }

        result.Reverse();
        return result;
    }

    public static string DeriveTitle(string prompt)
    {
        var normalized = string.Join(' ', prompt.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length == 0) return "Agent 工作区";
        return normalized.Length <= 60 ? normalized : string.Concat(normalized.AsSpan(0, 60), "…");
    }
}
