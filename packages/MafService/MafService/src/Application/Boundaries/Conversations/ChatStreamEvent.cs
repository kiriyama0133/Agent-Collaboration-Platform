using System.Text.Json;
using System.Text.Json.Serialization;

namespace MafService.Application.Boundaries.Conversations;

/// <summary>线上事件名，前端状态机按它分支.</summary>
public static class ChatEventNames
{
    public const string TurnStarted = "turn_started";
    public const string ThoughtStart = "thought_start";
    public const string ThoughtDelta = "thought_delta";
    public const string MessageDelta = "message_delta";
    public const string ToolCall = "tool_call";
    public const string ToolResult = "tool_result";
    public const string TurnFinished = "turn_finished";
    public const string Error = "error";
}

/// <summary>
/// SignalR 流的最小单元。字段按需序列化，客户端看到的就是
/// <c>{ "event": "tool_call", "toolName": "...", "args": {...} }</c> 这种形状.
/// </summary>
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
}

public static class ChatStreamEvents
{
    public static ChatStreamEvent TurnStarted(string modelId) => new()
    {
        Event = ChatEventNames.TurnStarted,
        Model = modelId
    };

    public static ChatStreamEvent ThoughtStart(string content) => new()
    {
        Event = ChatEventNames.ThoughtStart,
        Content = content
    };

    public static ChatStreamEvent ThoughtDelta(string content) => new()
    {
        Event = ChatEventNames.ThoughtDelta,
        Content = content
    };

    public static ChatStreamEvent MessageDelta(string content) => new()
    {
        Event = ChatEventNames.MessageDelta,
        Content = content
    };

    public static ChatStreamEvent ToolCall(string callId, string toolName, JsonElement? args) => new()
    {
        Event = ChatEventNames.ToolCall,
        ToolCallId = callId,
        ToolName = toolName,
        Args = args
    };

    public static ChatStreamEvent ToolResult(string callId, string toolName, string result, long durationMs, bool failed) => new()
    {
        Event = ChatEventNames.ToolResult,
        ToolCallId = callId,
        ToolName = toolName,
        Result = result,
        DurationMs = durationMs,
        Failed = failed
    };

    public static ChatStreamEvent TurnFinished(long durationMs) => new()
    {
        Event = ChatEventNames.TurnFinished,
        DurationMs = durationMs
    };

    public static ChatStreamEvent Error(string code, string message) => new()
    {
        Event = ChatEventNames.Error,
        Code = code,
        Message = message
    };
}

/// <summary>落库的 trace 步骤，字段与前端 AgentStep 对齐，历史会话可原样回放.</summary>
public sealed record ChatTraceStep(
    string Kind,
    string? Content,
    string? ToolName,
    JsonElement? Args,
    string? Result,
    long DurationMs,
    bool Failed);
