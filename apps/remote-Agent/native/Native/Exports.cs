using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Maf.Agent.Infrastructure;
using Maf.Agent.Native.Presentation;
using Microsoft.Extensions.Logging;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Agent.Native;

internal sealed record HostContext(string? ConnectionId, string? DataDir);
internal sealed record HostContextEnvelope([property: JsonPropertyName("__context")] HostContext? Context);
internal sealed record ListRequest(string? AgentId, int? Limit);
internal sealed record GetMessagesRequest(Guid ConversationId, int? Limit);
internal sealed record CreateRequest(string? Title, string? AgentId, string? ModelId);
internal sealed record RenameRequest(Guid ConversationId, string Title);
internal sealed record PinRequest(Guid ConversationId, bool Pinned);
internal sealed record DeleteRequest(Guid ConversationId);
internal sealed record AttachmentDto(string Name, string MediaType, string DataUrl, long Size);

internal sealed record StartChatContextOptionsRequest(
    bool? EnableSummarization,
    string? SummaryModelMode,
    string? SummaryProviderId,
    string? SummaryModelId,
    int? MaxContextTokens,
    int? CompressionThresholdTokens);

internal sealed record StartChatRequest(
    Guid ConversationId,
    string Prompt,
    int? MaxRounds,
    int? MaxContextTokens,
    string? Mode,
    int? HistoryWindow,
    [property: JsonPropertyName("__context")] HostContext? Context,
    AttachmentDto[]? Attachments,
    StartChatContextOptionsRequest? ContextOptions);

internal sealed record SubmitPlanDecisionRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string RequestId,
    bool Approved,
    string? SelectedOptionId,
    string? SelectedOptionLabel,
    string? CustomInput);

internal sealed record SubmitStudyDecisionRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string RequestId,
    bool Approved,
    string[]? SkippedUnitIds,
    string? StartUnitId,
    string? CustomInput);

internal sealed record GetStudyStateRequest(Guid ConversationId);

internal sealed record SubmitInterviewSetupRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string RequestId,
    bool Approved,
    int QuestionCount,
    string? MixMode,
    string? CustomInput);

internal sealed record GetInterviewStateRequest(Guid ConversationId);

internal sealed record StreamRequest(string? StreamId);

internal sealed record ClientToolDeclarationDto(string Name, string Description, JsonElement Parameters);

internal sealed record RegisterToolsRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string? AgentId,
    ClientToolDeclarationDto[]? Declarations);

internal sealed record SubmitToolResultRequest(
    [property: JsonPropertyName("__context")] HostContext? Context,
    string CallId,
    string? Result,
    bool Failed,
    AttachmentDto[]? Attachments);

internal sealed record ConfigureAiRequest(
    string Endpoint,
    string ApiKey,
    string ModelId,
    double? TimeoutSeconds,
    int? NetworkTimeoutMs);

internal sealed record ConfigureSummaryAiRequest(
    string? Mode,
    string? Endpoint,
    string? ApiKey,
    string? ModelId,
    double? TimeoutSeconds,
    int? NetworkTimeoutMs);

internal sealed record ConfigureSearchRequest(
    string ProviderId,
    string? ApiKey,
    string? Endpoint,
    int MaxResults);

internal sealed record TakeLogsRequest(long? Since);

internal sealed record UpsertMcpRequest(
    string? Id,
    string Name,
    string Transport,
    string? Command,
    string[]? Args,
    Dictionary<string, string>? Env,
    string? Endpoint,
    Dictionary<string, string>? Headers,
    bool? Enabled);

internal sealed record ToggleMcpRequest(string Id, bool Enabled);
internal sealed record RemoveMcpRequest(string Id);

internal sealed record MessageWireDto(
    Guid Id,
    int Sequence,
    string Role,
    string Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Steps,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TokenUsage? Usage,
    DateTime CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Attachments);

[JSExport]
public static class MafAgentModule
{
    public static string Init(string contextJson) => HostImpl.Init(contextJson);

    public static string Release(string contextJson) => HostImpl.Release(contextJson);

    public static Task<string> Invoke(string method, string payloadJson) => method switch
    {
        "Settings.snapshot" => Task.FromResult(SettingsImpl.Snapshot()),
        "Settings.configureAi" => SettingsImpl.ConfigureAi(payloadJson),
        "Settings.configureSummaryAi" => SettingsImpl.ConfigureSummaryAi(payloadJson),
        "Settings.configureSearch" => SettingsImpl.ConfigureSearch(payloadJson),
        "Conversations.list" => ConversationsImpl.List(payloadJson),
        "Conversations.getMessages" => ConversationsImpl.GetMessages(payloadJson),
        "Conversations.getStudyState" => ConversationsImpl.GetStudyState(payloadJson),
        "Conversations.getInterviewState" => ConversationsImpl.GetInterviewState(payloadJson),
        "Conversations.create" => ConversationsImpl.Create(payloadJson),
        "Conversations.rename" => ConversationsImpl.Rename(payloadJson),
        "Conversations.setPinned" => ConversationsImpl.SetPinned(payloadJson),
        "Conversations.remove" => ConversationsImpl.Remove(payloadJson),
        "Chat.start" => ChatImpl.Start(payloadJson),
        "Chat.next" => ChatImpl.Next(payloadJson),
        "Chat.cancel" => Task.FromResult(ChatImpl.Cancel(payloadJson)),
        "Chat.registerTools" => Task.FromResult(ChatImpl.RegisterTools(payloadJson)),
        "Chat.submitToolResult" => Task.FromResult(ChatImpl.SubmitToolResult(payloadJson)),
        "Chat.submitPlanDecision" => Task.FromResult(ChatImpl.SubmitPlanDecision(payloadJson)),
        "Chat.submitStudyDecision" => Task.FromResult(ChatImpl.SubmitStudyDecision(payloadJson)),
        "Chat.submitInterviewSetup" => Task.FromResult(ChatImpl.SubmitInterviewSetup(payloadJson)),
        "Mcp.list" => Task.FromResult(McpImpl.List()),
        "Mcp.upsert" => McpImpl.Upsert(payloadJson),
        "Mcp.setEnabled" => McpImpl.SetEnabled(payloadJson),
        "Mcp.remove" => McpImpl.Remove(payloadJson),
        "Diagnostics.takeLogs" => Task.FromResult(DiagnosticsImpl.TakeLogs(payloadJson)),
        _ => Task.FromResult(Json.Fail("unsupported_method", $"Maf.Agent 不支持方法: {method}"))
    };
}

internal static class HostImpl
{
    public static string Init(string contextJson)
    {
        try
        {
            var dataDir = Json.Deserialize<HostContextEnvelope>(contextJson)?.Context?.DataDir ?? string.Empty;
            var runtime = RuntimeHost.Initialize(dataDir);
            return Json.Ok(new { version = RuntimeHost.Version, database = runtime.Store.DbPath });
        }
        catch (Exception ex)
        {
            RingLog.Write(LogLevel.Error, "Host", $"init failed: {ex.Message}", ex);
            var err = ErrorTranslator.Translate(ex);
            return Json.Fail(err.Code, err.Message);
        }
    }

    public static string Release(string contextJson)
    {
        try
        {
            var connectionId = Json.Deserialize<HostContextEnvelope>(contextJson)?.Context?.ConnectionId;
            if (string.IsNullOrWhiteSpace(connectionId)) return Json.Ok(new { released = 0 });

            var released = ChatImpl.ReleaseConnection(connectionId);
            if (RuntimeHost.IsInitialized)
            {
                RuntimeHost.Current.ToolBroker.Unregister(connectionId);
            }

            return Json.Ok(new { released });
        }
        catch (Exception ex)
        {
            RingLog.Write(LogLevel.Error, "Host", $"release failed: {ex.Message}", ex);
            var err = ErrorTranslator.Translate(ex);
            return Json.Fail(err.Code, err.Message);
        }
    }
}

internal static class SettingsImpl
{
    public static string Snapshot()
    {
        if (!RuntimeHost.IsInitialized) return NotInitialized();

        var ai = RuntimeHost.Current.AiSettings.Current;
        var summaryAi = RuntimeHost.Current.SummaryAiSettings.Current;
        var search = RuntimeHost.Current.SearchSettings.Current;

        return Json.Ok(new
        {
            ai = new
            {
                endpoint = ai.Endpoint,
                modelId = ai.ModelId,
                timeoutSeconds = ai.NetworkTimeout?.TotalSeconds,
                hasApiKey = !string.IsNullOrWhiteSpace(ai.ApiKey)
            },
            summaryAi = new
            {
                mode = summaryAi.Mode,
                endpoint = summaryAi.Endpoint,
                modelId = summaryAi.ModelId,
                timeoutSeconds = summaryAi.NetworkTimeout?.TotalSeconds,
                hasApiKey = !string.IsNullOrWhiteSpace(summaryAi.ApiKey)
            },
            search = new
            {
                providerId = search.ProviderId,
                endpoint = search.Endpoint,
                maxResults = search.MaxResults,
                hasApiKey = !string.IsNullOrWhiteSpace(search.ApiKey)
            }
        });
    }

    public static Task<string> ConfigureSummaryAi(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return Task.FromResult(NotInitialized());

        try
        {
            var req = Json.Deserialize<ConfigureSummaryAiRequest>(requestJson)
                ?? throw new InputValidationException("configureSummaryAi 缺少请求体");

            TimeSpan? timeout = req.TimeoutSeconds is > 0
                ? TimeSpan.FromSeconds(req.TimeoutSeconds.Value)
                : req.NetworkTimeoutMs is > 0
                    ? TimeSpan.FromMilliseconds(req.NetworkTimeoutMs.Value)
                    : null;

            var saved = RuntimeHost.Current.SummaryAiSettings.Update(
                req.Mode,
                req.Endpoint,
                req.ApiKey,
                req.ModelId,
                timeout);

            return Task.FromResult(Json.Ok(new
            {
                mode = saved.Mode,
                endpoint = saved.Endpoint,
                modelId = saved.ModelId,
                hasApiKey = !string.IsNullOrWhiteSpace(saved.ApiKey)
            }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Fail(ex));
        }
    }

    public static Task<string> ConfigureAi(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return Task.FromResult(NotInitialized());

        try
        {
            var req = Json.Deserialize<ConfigureAiRequest>(requestJson)
                ?? throw new InputValidationException("configureAi 缺少请求体");

            TimeSpan? timeout = req.TimeoutSeconds is > 0
                ? TimeSpan.FromSeconds(req.TimeoutSeconds.Value)
                : req.NetworkTimeoutMs is > 0
                    ? TimeSpan.FromMilliseconds(req.NetworkTimeoutMs.Value)
                    : null;

            var saved = RuntimeHost.Current.AiSettings.Update(req.Endpoint, req.ApiKey, req.ModelId, timeout);
            return Task.FromResult(Json.Ok(new
            {
                endpoint = saved.Endpoint,
                modelId = saved.ModelId,
                hasApiKey = !string.IsNullOrWhiteSpace(saved.ApiKey)
            }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Fail(ex));
        }
    }

    public static Task<string> ConfigureSearch(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return Task.FromResult(NotInitialized());

        try
        {
            var req = Json.Deserialize<ConfigureSearchRequest>(requestJson)
                ?? throw new InputValidationException("configureSearch 缺少请求体");

            var saved = RuntimeHost.Current.SearchSettings.Update(req.ProviderId, req.ApiKey, req.Endpoint, req.MaxResults);
            return Task.FromResult(Json.Ok(new
            {
                providerId = saved.ProviderId,
                endpoint = saved.Endpoint,
                maxResults = saved.MaxResults,
                hasApiKey = !string.IsNullOrWhiteSpace(saved.ApiKey)
            }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Fail(ex));
        }
    }

    internal static string NotInitialized() => Json.Fail("not_initialized", "Maf.Agent 尚未初始化，请先调用 Host.init");

    internal static string Fail(Exception ex)
    {
        var err = ErrorTranslator.Translate(ex);
        return Json.Fail(err.Code, err.Message);
    }
}

internal static class ConversationsImpl
{
    public static async Task<string> List(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<ListRequest>(requestJson);
            var rows = await RuntimeHost.Current.Sessions.ListAsync(req?.AgentId, req?.Limit);
            return Json.Ok(rows);
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> GetMessages(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<GetMessagesRequest>(requestJson)
                ?? throw new InputValidationException("getMessages 需要 conversationId");
            var items = await RuntimeHost.Current.Sessions.GetMessagesAsync(req.ConversationId, req.Limit);
            return Json.Ok(items.Select(ToWireMessage));
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> GetStudyState(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<GetStudyStateRequest>(requestJson)
                ?? throw new InputValidationException("getStudyState 需要 conversationId");
            var state = await RuntimeHost.Current.StudyStates.LoadAsync(req.ConversationId, CancellationToken.None);
            return Json.Ok(state is null ? null : StreamEventPresenter.ToWire(state));
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> GetInterviewState(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<GetInterviewStateRequest>(requestJson)
                ?? throw new InputValidationException("getInterviewState 需要 conversationId");
            var state = await RuntimeHost.Current.InterviewStates.LoadAsync(req.ConversationId, CancellationToken.None);
            return Json.Ok(state is null ? null : StreamEventPresenter.ToWire(state));
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> Create(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<CreateRequest>(requestJson)
                ?? throw new InputValidationException("create 需要 agentId（项目 ID）");
            var created = await RuntimeHost.Current.Sessions.CreateAsync(req.AgentId, req.Title, req.ModelId);
            return Json.Ok(new
            {
                conversationId = created.Id,
                title = created.Title,
                agentId = created.ProjectId,
                modelId = created.ModelId,
                status = (int)created.Status,
                lastSequence = created.LastSequence,
                createdAt = created.CreatedAt,
                updatedAt = created.UpdatedAt
            });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> Rename(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<RenameRequest>(requestJson)
                ?? throw new InputValidationException("rename 需要 conversationId 与 title");
            var renamed = await RuntimeHost.Current.Sessions.RenameAsync(req.ConversationId, req.Title);
            return Json.Ok(new { conversationId = renamed.Id, title = renamed.Title, updatedAt = renamed.UpdatedAt });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> SetPinned(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<PinRequest>(requestJson)
                ?? throw new InputValidationException("setPinned 需要 conversationId 与 pinned");
            var pinned = await RuntimeHost.Current.Sessions.SetPinnedAsync(req.ConversationId, req.Pinned);
            return Json.Ok(new { conversationId = pinned.Id, isPinned = pinned.IsPinned });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> Remove(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<DeleteRequest>(requestJson)
                ?? throw new InputValidationException("remove 需要 conversationId");
            await RuntimeHost.Current.Sessions.DeleteAsync(req.ConversationId);
            return Json.Ok(new { conversationId = req.ConversationId });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    private static MessageWireDto ToWireMessage(SessionItemReadModel item) => new(
        item.Id,
        item.Sequence,
        item.Role,
        SessionContent.ExtractText(item.ContentJson),
        SessionContent.ExtractArray(item.ContentJson, "steps"),
        item.InputTokens is null && item.OutputTokens is null
            ? null
            : new TokenUsage(item.InputTokens ?? 0, item.OutputTokens ?? 0, item.CachedInputTokens ?? 0, item.ReasoningTokens ?? 0),
        item.CreatedAt,
        SessionContent.ExtractArray(item.ContentJson, "attachments"));
}

internal static class ChatImpl
{
    private const string DefaultConnectionId = "default";
    private static readonly ConcurrentDictionary<string, StreamSession> Streams = new();

    public static async Task<string> Start(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<StartChatRequest>(requestJson)
                ?? throw new InputValidationException("start 需要 conversationId 与 prompt");

            var attachments = DataUrlAttachmentCodec.DecodeList(
                req.Attachments,
                a => (a.Name, a.MediaType, a.DataUrl, a.Size),
                "attachments");
            var prepared = await RuntimeHost.Current.Sessions.PrepareTurnAsync(
                req.ConversationId,
                req.Prompt,
                req.HistoryWindow,
                attachments);

            var connectionId = string.IsNullOrWhiteSpace(req.Context?.ConnectionId) ? DefaultConnectionId : req.Context.ConnectionId;
            var streamId = Guid.NewGuid().ToString("N");
            var session = new StreamSession(connectionId);
            var maxRounds = req.MaxRounds;
            var maxContextTokens = req.MaxContextTokens;
            var mode = req.Mode;
            var contextOptions = req.ContextOptions is null
                ? null
                : new ContextOptionsDto(
                    EnableSummarization: req.ContextOptions.EnableSummarization ?? true,
                    SummaryModelMode: req.ContextOptions.SummaryModelMode,
                    SummaryProviderId: req.ContextOptions.SummaryProviderId,
                    SummaryModelId: req.ContextOptions.SummaryModelId,
                    MaxContextTokens: req.ContextOptions.MaxContextTokens,
                    CompressionThresholdTokens: req.ContextOptions.CompressionThresholdTokens);
            Streams[streamId] = session;

            _ = Task.Run(async () =>
            {
                var token = session.Token;
                try
                {
                    await foreach (var evt in RuntimeHost.Current.Runner.RunAsync(
                        prepared,
                        connectionId,
                        maxRounds,
                        mode,
                        session.RegisterPlanWaiter,
                        token,
                        maxContextTokens,
                        session.RegisterStudyWaiter,
                        session.RegisterInterviewWaiter,
                        contextOptions))
                    {
                        await session.Events.Writer.WriteAsync(evt, token);
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    RingLog.Write(LogLevel.Error, "AgentChat", $"stream {streamId} failed: {ex.Message}", ex);
                    var err = ErrorTranslator.Translate(ex);
                    session.Events.Writer.TryWrite(ChatStreamEvents.Error(err.Code, err.Message));
                }
                finally
                {
                    session.Events.Writer.TryComplete();
                    session.DisposeProducer();
                    if (session.IsCancelled)
                    {
                        Streams.TryRemove(streamId, out _);
                    }
                }
            });

            return Json.Ok(new
            {
                streamId,
                conversationId = prepared.ConversationId,
                agentId = prepared.ProjectId,
                modelId = prepared.ModelId
            });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> Next(string requestJson)
    {
        var streamId = Json.Deserialize<StreamRequest>(requestJson)?.StreamId;
        if (string.IsNullOrWhiteSpace(streamId) || !Streams.TryGetValue(streamId, out var session))
        {
            return Json.Ok(null);
        }

        try
        {
            var evt = await session.Events.Reader.ReadAsync();
            return Json.Ok(StreamEventPresenter.ToWire(evt));
        }
        catch (ChannelClosedException)
        {
            return Json.Ok(null);
        }
        finally
        {
            if (session.Events.Reader.Completion.IsCompleted)
            {
                Streams.TryRemove(streamId, out _);
            }
        }
    }

    public static string Cancel(string requestJson)
    {
        var streamId = Json.Deserialize<StreamRequest>(requestJson)?.StreamId;
        var cancelled = !string.IsNullOrWhiteSpace(streamId) && CancelStream(streamId);
        return Json.Ok(new { cancelled });
    }

    public static string RegisterTools(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<RegisterToolsRequest>(requestJson)
                ?? throw new InputValidationException("registerTools 缺少请求体");

            var declarations = (req.Declarations ?? [])
                .Where(d => d is not null)
                .Select(d => new ClientToolDeclaration(d.Name, d.Description, d.Parameters))
                .ToList();

            var connId = string.IsNullOrWhiteSpace(req.Context?.ConnectionId) ? DefaultConnectionId : req.Context.ConnectionId;
            RuntimeHost.Current.ToolBroker.Register(connId, req.AgentId, declarations);
            return Json.Ok(new { count = declarations.Count });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static string SubmitToolResult(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<SubmitToolResultRequest>(requestJson)
                ?? throw new InputValidationException("submitToolResult 需要 callId");
            if (string.IsNullOrWhiteSpace(req.CallId))
            {
                throw new InputValidationException("callId 不能为空");
            }

            var validatedAttachments = DataUrlAttachmentCodec.DecodeList(
                req.Attachments,
                a => (a.Name, a.MediaType, a.DataUrl, a.Size),
                "toolAttachments");

            var connId = string.IsNullOrWhiteSpace(req.Context?.ConnectionId) ? DefaultConnectionId : req.Context.ConnectionId;
            var accepted = RuntimeHost.Current.ToolBroker.TryComplete(
                connId,
                req.CallId,
                req.Result ?? string.Empty,
                req.Failed,
                validatedAttachments);

            return Json.Ok(new { accepted });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static string SubmitPlanDecision(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<SubmitPlanDecisionRequest>(requestJson)
                ?? throw new InputValidationException("submitPlanDecision 缺少请求体");
            if (string.IsNullOrWhiteSpace(req.RequestId))
            {
                throw new InputValidationException("requestId 不能为空");
            }

            var connId = string.IsNullOrWhiteSpace(req.Context?.ConnectionId) ? DefaultConnectionId : req.Context.ConnectionId;
            var decision = new PlanDecisionDto(
                req.Approved,
                req.SelectedOptionId,
                req.SelectedOptionLabel,
                req.CustomInput);

            var accepted = false;
            foreach (var (_, session) in Streams)
            {
                if (session.ConnectionId == connId && session.TryCompletePlan(req.RequestId, decision))
                {
                    accepted = true;
                    break;
                }
            }

            return Json.Ok(new { accepted });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static string SubmitStudyDecision(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<SubmitStudyDecisionRequest>(requestJson)
                ?? throw new InputValidationException("submitStudyDecision 缺少请求体");
            if (string.IsNullOrWhiteSpace(req.RequestId))
            {
                throw new InputValidationException("requestId 不能为空");
            }

            var connId = string.IsNullOrWhiteSpace(req.Context?.ConnectionId) ? DefaultConnectionId : req.Context.ConnectionId;
            var decision = new StudyPlanDecisionDto(
                req.Approved,
                req.SkippedUnitIds,
                req.StartUnitId,
                req.CustomInput);

            var accepted = false;
            foreach (var (_, session) in Streams)
            {
                if (session.ConnectionId == connId && session.TryCompleteStudy(req.RequestId, decision))
                {
                    accepted = true;
                    break;
                }
            }

            return Json.Ok(new { accepted });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static string SubmitInterviewSetup(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();

        try
        {
            var req = Json.Deserialize<SubmitInterviewSetupRequest>(requestJson)
                ?? throw new InputValidationException("submitInterviewSetup 缺少请求体");
            if (string.IsNullOrWhiteSpace(req.RequestId))
                throw new InputValidationException("requestId 不能为空");

            var connId = string.IsNullOrWhiteSpace(req.Context?.ConnectionId) ? DefaultConnectionId : req.Context.ConnectionId;
            var decision = new InterviewSetupDecisionDto(
                req.Approved,
                InterviewStateRepository.NormalizeCount(req.QuestionCount),
                InterviewStateRepository.NormalizeMixMode(req.MixMode),
                req.CustomInput);

            var accepted = false;
            foreach (var (_, session) in Streams)
            {
                if (session.ConnectionId == connId && session.TryCompleteInterview(req.RequestId, decision))
                {
                    accepted = true;
                    break;
                }
            }

            return Json.Ok(new { accepted });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    internal static int ReleaseConnection(string connectionId)
    {
        var released = 0;
        foreach (var (streamId, session) in Streams)
        {
            if (session.ConnectionId == connectionId && CancelStream(streamId))
            {
                released++;
            }
        }

        return released;
    }

    private static bool CancelStream(string streamId)
    {
        if (!Streams.TryRemove(streamId, out var session)) return false;
        session.Cancel();
        return true;
    }

    private sealed class StreamSession
    {
        private readonly Lock _gate = new();
        private CancellationTokenSource? _cts = new();

        public string ConnectionId { get; }
        public bool IsCancelled { get; private set; }
        public CancellationToken Token { get; }
        private readonly ConcurrentDictionary<string, TaskCompletionSource<PlanDecisionDto>> _pendingPlans = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<StudyPlanDecisionDto>> _pendingStudies = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<InterviewSetupDecisionDto>> _pendingInterviews = new(StringComparer.Ordinal);

        public Channel<ChatStreamEvent> Events { get; } = Channel.CreateBounded<ChatStreamEvent>(
            new BoundedChannelOptions(256)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.Wait
            });

        public StreamSession(string connectionId)
        {
            ConnectionId = connectionId;
            Token = _cts.Token;
        }

        public TaskCompletionSource<PlanDecisionDto> RegisterPlanWaiter(string requestId)
        {
            var tcs = new TaskCompletionSource<PlanDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingPlans[requestId] = tcs;
            return tcs;
        }

        public bool TryCompletePlan(string requestId, PlanDecisionDto decision)
            => _pendingPlans.TryRemove(requestId, out var tcs) && tcs.TrySetResult(decision);

        public TaskCompletionSource<StudyPlanDecisionDto> RegisterStudyWaiter(string requestId)
        {
            var tcs = new TaskCompletionSource<StudyPlanDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingStudies[requestId] = tcs;
            return tcs;
        }

        public bool TryCompleteStudy(string requestId, StudyPlanDecisionDto decision)
            => _pendingStudies.TryRemove(requestId, out var tcs) && tcs.TrySetResult(decision);

        public TaskCompletionSource<InterviewSetupDecisionDto> RegisterInterviewWaiter(string requestId)
        {
            var tcs = new TaskCompletionSource<InterviewSetupDecisionDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingInterviews[requestId] = tcs;
            return tcs;
        }

        public bool TryCompleteInterview(string requestId, InterviewSetupDecisionDto decision)
            => _pendingInterviews.TryRemove(requestId, out var tcs) && tcs.TrySetResult(decision);

        public void Cancel()
        {
            lock (_gate)
            {
                IsCancelled = true;
                _cts?.Cancel();
            }

            foreach (var key in _pendingPlans.Keys)
            {
                if (_pendingPlans.TryRemove(key, out var tcs)) tcs.TrySetCanceled();
            }
            foreach (var key in _pendingStudies.Keys)
            {
                if (_pendingStudies.TryRemove(key, out var tcs)) tcs.TrySetCanceled();
            }
            foreach (var key in _pendingInterviews.Keys)
            {
                if (_pendingInterviews.TryRemove(key, out var tcs)) tcs.TrySetCanceled();
            }
        }

        public void DisposeProducer()
        {
            lock (_gate)
            {
                _cts?.Dispose();
                _cts = null;
            }
        }
    }
}

internal static class McpImpl
{
    public static string List()
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();
        try
        {
            return Json.Ok(RuntimeHost.Current.Mcp.ListServers());
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> Upsert(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();
        try
        {
            var req = Json.Deserialize<UpsertMcpRequest>(requestJson)
                ?? throw new InputValidationException("Mcp.upsert 缺少请求体");
            var saved = await RuntimeHost.Current.Mcp.UpsertAsync(new McpServerConfig(
                req.Id ?? string.Empty,
                req.Name,
                req.Transport,
                req.Command,
                req.Args,
                req.Env,
                req.Endpoint,
                req.Headers,
                req.Enabled ?? true));
            return Json.Ok(saved);
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> SetEnabled(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();
        try
        {
            var req = Json.Deserialize<ToggleMcpRequest>(requestJson)
                ?? throw new InputValidationException("Mcp.setEnabled 缺少请求体");
            var updated = await RuntimeHost.Current.Mcp.SetEnabledAsync(req.Id, req.Enabled)
                ?? throw new NotFoundException($"MCP 服务 {req.Id} 不存在");
            return Json.Ok(updated);
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }

    public static async Task<string> Remove(string requestJson)
    {
        if (!RuntimeHost.IsInitialized) return SettingsImpl.NotInitialized();
        try
        {
            var req = Json.Deserialize<RemoveMcpRequest>(requestJson)
                ?? throw new InputValidationException("Mcp.remove 缺少请求体");
            var removed = await RuntimeHost.Current.Mcp.RemoveAsync(req.Id);
            return Json.Ok(new { removed });
        }
        catch (Exception ex)
        {
            return SettingsImpl.Fail(ex);
        }
    }
}

internal static class DiagnosticsImpl
{
    public static string TakeLogs(string requestJson)
    {
        var since = Json.Deserialize<TakeLogsRequest>(requestJson)?.Since ?? 0;
        var entries = RingLog.Since(since);
        return Json.Ok(new
        {
            version = RuntimeHost.Version,
            lastSequence = entries.Count > 0 ? entries[^1].Seq : since,
            entries
        });
    }
}
