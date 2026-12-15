using System.Text.Json;
using System.Text.Json.Serialization;
using Maf.Chat.Domain;

namespace Maf.Chat.Application;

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

public sealed record ConversationReadModel(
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

public sealed record ConversationItemReadModel(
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

public sealed record ChatTurnMessage(
    string Role,
    string Text,
    IReadOnlyList<ChatAttachment>? Attachments = null);

public sealed record PreparedChatTurn(
    Guid ConversationId,
    string Title,
    string ModelId,
    IReadOnlyList<ChatTurnMessage> Messages);

public sealed record ChatTurnPersistRecord(
    Guid ConversationId,
    string ModelId,
    string UserText,
    string AssistantText,
    IReadOnlyList<ChatTraceStep> Steps,
    TokenUsage? Usage,
    IReadOnlyList<ChatAttachment>? Attachments);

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
}

public static class ConversationContent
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
