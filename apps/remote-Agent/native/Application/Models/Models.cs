using System.Text.Json;
using System.Text.Json.Serialization;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

public sealed record AiConfig(string Endpoint, string ApiKey, string ModelId, TimeSpan? NetworkTimeout = null);

public sealed record SearchConfig(string ProviderId, string ApiKey, string Endpoint = "", int MaxResults = 5)
{
    public const string DeepSeek = "deepseek";
    public const string Bocha = "bocha";

    public static bool IsKnown(string? id)
        => string.Equals(id, DeepSeek, StringComparison.OrdinalIgnoreCase)
           || string.Equals(id, Bocha, StringComparison.OrdinalIgnoreCase);
}

public sealed record SearchHit(string Title, string Url, string Text, string? Site, string? Published);

public sealed record ProviderAdapter(
    string Name,
    bool RequiresReasoningEcho,
    int? InputTokenBudget,
    int? MaxOutputTokens);

public sealed record SessionReadModel(
    Guid Id,
    string Title,
    bool IsPinned,
    string AgentId,
    Guid? UserId,
    Guid? TenantId,
    string ModelId,
    int LastSequence,
    int Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record SessionItemReadModel(
    Guid Id,
    Guid ConversationId,
    int Sequence,
    string Role,
    string ContentJson,
    DateTime CreatedAt,
    int? InputTokens,
    int? OutputTokens,
    int? CachedInputTokens,
    int? ReasoningTokens);

public sealed record TurnMessage(
    string Role,
    string Text,
    IReadOnlyList<ChatAttachment>? Attachments = null);

public sealed record PreparedAgentTurn(
    Guid ConversationId,
    string ProjectId,
    string Title,
    string ModelId,
    IReadOnlyList<TurnMessage> Messages);

public sealed record AgentTurnPersistRecord(
    Guid ConversationId,
    string ProjectId,
    string ModelId,
    string UserText,
    string AssistantText,
    IReadOnlyList<ChatTraceStep> Steps,
    TokenUsage? Usage,
    IReadOnlyList<ChatAttachment>? Attachments);

public sealed record ClientToolDeclaration(string Name, string Description, JsonElement Parameters);

public sealed record ClientToolResult(string Result, bool Failed, IReadOnlyList<ChatAttachment>? Attachments = null);

public interface IAgentTool
{
    AITool Definition { get; }
    bool IsAvailable => true;
}

public interface IClientTool : IAgentTool
{
    JsonElement Parameters => default;
    Task<ClientToolResult> InvokeAsync(string callId, IDictionary<string, object?>? arguments, CancellationToken cancellationToken);
}

public sealed record PlanStepDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description);

public sealed record PlanOptionDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("recommended")] bool Recommended = false);

public sealed record PlanProposalDto(
    [property: JsonPropertyName("requestId")] string RequestId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("steps")] IReadOnlyList<PlanStepDto> Steps,
    [property: JsonPropertyName("question")] string Question,
    [property: JsonPropertyName("options")] IReadOnlyList<PlanOptionDto> Options);

public sealed record PlanDecisionDto(
    [property: JsonPropertyName("approved")] bool Approved,
    [property: JsonPropertyName("selectedOptionId")] string? SelectedOptionId,
    [property: JsonPropertyName("selectedOptionLabel")] string? SelectedOptionLabel,
    [property: JsonPropertyName("customInput")] string? CustomInput);

public interface IClientToolBroker
{
    void Register(string connectionId, string? projectId, IReadOnlyList<ClientToolDeclaration> declarations);
    void Unregister(string connectionId);
    IReadOnlyList<IAgentTool> Resolve(string connectionId, string? projectId);
    Task<ClientToolResult> RequestAsync(string connectionId, string callId, string toolName, JsonElement? arguments, CancellationToken cancellationToken);
    bool TryComplete(string connectionId, string callId, string result, bool failed, IReadOnlyList<ChatAttachment>? attachments = null);
}

public sealed record ChatTraceStep(
    string Kind,
    string? Content,
    string? ToolName,
    JsonElement? Args,
    string? Result,
    long DurationMs,
    bool Failed);

public sealed record ChatStreamEvent
{
    [JsonPropertyName("event")]
    public required string Event { get; init; }

    [JsonPropertyName("content")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Content { get; init; }

    [JsonPropertyName("toolCallId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; init; }

    [JsonPropertyName("toolName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolName { get; init; }

    [JsonPropertyName("args")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Args { get; init; }

    [JsonPropertyName("result")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Result { get; init; }

    [JsonPropertyName("durationMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; init; }

    [JsonPropertyName("failed")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Failed { get; init; }

    [JsonPropertyName("code")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Code { get; init; }

    [JsonPropertyName("message")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    [JsonPropertyName("model")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    [JsonPropertyName("round")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Round { get; init; }

    [JsonPropertyName("inputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? InputTokens { get; init; }

    [JsonPropertyName("outputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? OutputTokens { get; init; }

    [JsonPropertyName("cachedInputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CachedInputTokens { get; init; }

    [JsonPropertyName("reasoningTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ReasoningTokens { get; init; }

    [JsonPropertyName("estimatedInputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? EstimatedInputTokens { get; init; }

    [JsonPropertyName("budgetTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BudgetTokens { get; init; }

    [JsonPropertyName("droppedMessages")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DroppedMessages { get; init; }

    [JsonPropertyName("plan")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanProposalDto? Plan { get; init; }

    [JsonPropertyName("planDecision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanDecisionDto? PlanDecision { get; init; }

    [JsonPropertyName("studyPlan")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyPlanProposalDto? StudyPlan { get; init; }

    [JsonPropertyName("studyPlanDecision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyPlanDecisionDto? StudyPlanDecision { get; init; }

    [JsonPropertyName("studyState")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyStateDto? StudyState { get; init; }

    [JsonPropertyName("interviewSetup")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterviewSetupProposalDto? InterviewSetup { get; init; }

    [JsonPropertyName("interviewSetupDecision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterviewSetupDecisionDto? InterviewSetupDecision { get; init; }

    [JsonPropertyName("interviewState")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterviewStateDto? InterviewState { get; init; }
}

public static class ChatStreamEvents
{
    public static ChatStreamEvent TurnStarted(string modelId, int estimatedTokens, int? budgetTokens, int dropped) => new()
    {
        Event = "turn_started",
        Model = modelId,
        EstimatedInputTokens = estimatedTokens,
        BudgetTokens = budgetTokens is > 0 ? budgetTokens : null,
        DroppedMessages = dropped
    };

    public static ChatStreamEvent ThoughtStart(string content) => new() { Event = "thought_start", Content = content };
    public static ChatStreamEvent ThoughtDelta(string content) => new() { Event = "thought_delta", Content = content };
    public static ChatStreamEvent MessageDelta(string content) => new() { Event = "message_delta", Content = content };

    public static ChatStreamEvent ToolCall(string callId, string toolName, JsonElement? args) => new()
    {
        Event = "tool_call",
        ToolCallId = callId,
        ToolName = toolName,
        Args = args
    };

    public static ChatStreamEvent ToolResult(string callId, string toolName, string result, long durationMs, bool failed) => new()
    {
        Event = "tool_result",
        ToolCallId = callId,
        ToolName = toolName,
        Result = result,
        DurationMs = durationMs,
        Failed = failed
    };

    public static ChatStreamEvent Usage(int round, TokenUsage usage) => new()
    {
        Event = "usage",
        Round = round,
        InputTokens = usage.InputTokens,
        OutputTokens = usage.OutputTokens,
        CachedInputTokens = usage.CachedInputTokens,
        ReasoningTokens = usage.ReasoningTokens
    };

    public static ChatStreamEvent TurnFinished(long durationMs) => new() { Event = "turn_finished", DurationMs = durationMs };
    public static ChatStreamEvent Error(string code, string message) => new() { Event = "error", Code = code, Message = message };
    public static ChatStreamEvent ConversationsChanged() => new() { Event = "conversations_changed" };
    public static ChatStreamEvent PlanApprovalRequested(PlanProposalDto plan) => new() { Event = "plan_approval_requested", Plan = plan };
    public static ChatStreamEvent PlanApprovalResolved(PlanDecisionDto decision) => new() { Event = "plan_approval_resolved", PlanDecision = decision };
    public static ChatStreamEvent StudyPlanRequested(StudyPlanProposalDto plan) => new() { Event = "study_plan_requested", StudyPlan = plan };
    public static ChatStreamEvent StudyPlanResolved(StudyPlanDecisionDto decision) => new() { Event = "study_plan_resolved", StudyPlanDecision = decision };
    public static ChatStreamEvent StudyStateUpdated(StudyStateDto state) => new() { Event = "study_state_updated", StudyState = state };
    public static ChatStreamEvent InterviewSetupRequested(InterviewSetupProposalDto setup) => new() { Event = "interview_setup_requested", InterviewSetup = setup };
    public static ChatStreamEvent InterviewSetupResolved(InterviewSetupDecisionDto decision) => new() { Event = "interview_setup_resolved", InterviewSetupDecision = decision };
    public static ChatStreamEvent InterviewStateUpdated(InterviewStateDto state) => new() { Event = "interview_state_updated", InterviewState = state };
}

public sealed record InterviewQuestionDto(
    string Id,
    int Index,
    string Type,
    string Title,
    string Topic,
    string? SourceRef = null,
    string? FilePath = null,
    string Status = "pending",
    int? Score = null,
    string? Feedback = null);

public sealed record InterviewStateDto(
    string Title,
    string Phase,
    int QuestionCount,
    string MixMode,
    string? TopicFocus,
    IReadOnlyList<InterviewQuestionDto> Questions,
    int CurrentIndex,
    bool FollowUpUsed = false,
    string? UserPreference = null,
    IReadOnlyList<string>? PreviousAskedTitles = null);

public sealed record InterviewSetupProposalDto(
    string RequestId,
    string Title,
    string Summary,
    int RecommendedCount,
    string RecommendedMixMode,
    IReadOnlyList<string> SuggestedTopics,
    bool RagAvailable,
    string Question);

public sealed record InterviewSetupDecisionDto(
    bool Approved,
    int QuestionCount,
    string MixMode,
    string? CustomInput = null);

public static class SessionContent
{
    public static string ExtractText(string contentJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(contentJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("text", out var text)
                && text.ValueKind == JsonValueKind.String)
            {
                return text.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
        }

        return contentJson;
    }

    public static JsonElement? ExtractArray(string contentJson, string propertyName)
    {
        try
        {
            using var doc = JsonDocument.Parse(contentJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(propertyName, out var prop)
                && prop.ValueKind == JsonValueKind.Array)
            {
                return prop.Clone();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    public static IReadOnlyList<ChatAttachment> ExtractAttachments(string contentJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(contentJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("attachments", out var prop)
                || prop.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var list = new List<ChatAttachment>();
            foreach (var item in prop.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "image" : "image";
                var mediaType = item.TryGetProperty("mediaType", out var mt) && mt.ValueKind == JsonValueKind.String ? mt.GetString() ?? string.Empty : string.Empty;
                var dataUrl = item.TryGetProperty("dataUrl", out var du) && du.ValueKind == JsonValueKind.String ? du.GetString() ?? string.Empty : string.Empty;
                var size = item.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var parsedSize) ? parsedSize : 0L;

                var candidate = new ChatAttachment(name, mediaType, dataUrl, size);
                if (candidate.IsSupportedImage && candidate.TryDecode() is { Length: > 0 })
                {
                    list.Add(candidate);
                    if (list.Count >= ChatAttachment.MaxPerMessage) break;
                }
            }

            return list;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
