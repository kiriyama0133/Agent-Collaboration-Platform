using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 将前端跨进程工具 (<see cref="IClientTool"/>) 与原生服务端工具适配为支持并发调用的 <see cref="AIFunction"/>。
/// </summary>
internal static class AgentToolAdapters
{
    public const int MaxIdleRounds = 3;
    public const int MaxToolResultChars = 32_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    public static List<AITool> WrapAll(
        IReadOnlyList<IAgentTool> tools,
        AgentTurnState state,
        IChatEventPublisher eventPublisher,
        ILogger logger)
    {
        var wrapped = new List<AITool>(tools.Count);
        foreach (var tool in tools)
        {
            if (tool is IClientTool clientTool)
            {
                wrapped.Add(new InvocableClientAIFunction(clientTool, state, eventPublisher, logger));
            }
            else if (tool.Definition is AIFunction serverFn)
            {
                wrapped.Add(new TracingServerAIFunction(serverFn, state, eventPublisher, logger));
            }
        }
        return wrapped;
    }

    public static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    private static async Task CheckToolHealthAsync(
        bool failed,
        FunctionInvocationContext? ctx,
        AgentTurnState state,
        IChatEventPublisher eventPublisher,
        CancellationToken cancellationToken)
    {
        var iteration = ctx?.Iteration ?? state.CurrentRound;
        var batchSize = ctx?.FunctionCount ?? 1;
        var evaluation = state.RecordToolOutcome(iteration, batchSize, failed, MaxIdleRounds);
        if (!evaluation.ShouldTripCircuitBreaker) return;

        if (ctx is not null) ctx.Terminate = true;
        if (state.TryTripCircuitBreaker())
        {
            await eventPublisher.PublishAsync(
                ChatStreamEvents.Error("tool_stuck", $"连续 {MaxIdleRounds} 轮工具调用全部失败，本轮已中止"),
                cancellationToken);
        }
    }

    private sealed class InvocableClientAIFunction(
        IClientTool clientTool,
        AgentTurnState state,
        IChatEventPublisher eventPublisher,
        ILogger logger) : AIFunction
    {
        public override string Name => clientTool.Definition.Name;
        public override string Description => clientTool.Definition.Description;
        public override JsonElement JsonSchema => clientTool.Parameters;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var ctx = FunctionInvokingChatClient.CurrentContext;
            var callId = ctx?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await eventPublisher.PublishAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var dict = arguments.Count > 0
                    ? arguments.ToDictionary(kv => kv.Key, kv => kv.Value)
                    : null;
                var outcome = await clientTool.InvokeAsync(callId, dict, cancellationToken);
                var resultText = Clip(outcome.Result);

                if (outcome.Attachments is { Count: > 0 })
                {
                    state.RecordToolImages(callId, Name, outcome.Attachments);
                }

                await eventPublisher.PublishAsync(ChatStreamEvents.ToolResult(callId, Name, resultText, sw.ElapsedMilliseconds, outcome.Failed), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, resultText, sw.ElapsedMilliseconds, outcome.Failed));

                await CheckToolHealthAsync(outcome.Failed, ctx, state, eventPublisher, cancellationToken);
                return resultText;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Client tool {ToolName} failed", Name);
                var resultText = Clip(ex.Message);
                await eventPublisher.PublishAsync(ChatStreamEvents.ToolResult(callId, Name, resultText, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, resultText, sw.ElapsedMilliseconds, true));
                await CheckToolHealthAsync(true, ctx, state, eventPublisher, cancellationToken);
                return resultText;
            }
        }
    }

    private sealed class TracingServerAIFunction(
        AIFunction inner,
        AgentTurnState state,
        IChatEventPublisher eventPublisher,
        ILogger logger) : DelegatingAIFunction(inner)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var ctx = FunctionInvokingChatClient.CurrentContext;
            var callId = ctx?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await eventPublisher.PublishAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var raw = await base.InvokeCoreAsync(arguments, cancellationToken);
                var (text, isError, images) = ExtractServerToolOutput(raw);
                if (images.Count > 0)
                {
                    var attachments = images
                        .Select(img => new ChatAttachment(
                            $"{Name}.png",
                            img.MediaType ?? "image/png",
                            img.Data,
                            img.Data.Length))
                        .ToList();
                    state.RecordToolImages(callId, Name, attachments);
                }

                var clipped = Clip(text);
                await eventPublisher.PublishAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, isError), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, isError));
                await CheckToolHealthAsync(isError, ctx, state, eventPublisher, cancellationToken);
                return clipped;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Server tool {ToolName} failed", Name);
                var clipped = Clip(ex.Message);
                await eventPublisher.PublishAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, true));
                await CheckToolHealthAsync(true, ctx, state, eventPublisher, cancellationToken);
                return clipped;
            }
        }
    }

    internal static (string Text, bool IsError, List<DataContent> Images) ExtractServerToolOutput(object? raw)
    {
        var images = new List<DataContent>();
        switch (raw)
        {
            case null:
                return (string.Empty, false, images);
            case string str:
                return (str, false, images);
            case DataContent data when IsSupportedImageMime(data.MediaType):
                images.Add(data);
                return ($"[image: {data.MediaType}, {data.Data.Length} bytes]", false, images);
            case AIContent singleContent:
                return ExtractFromAiContents([singleContent], images);
            case IEnumerable<AIContent> contentList:
                return ExtractFromAiContents(contentList, images);
            case JsonElement json:
                return ExtractFromJsonElement(json, images);
            default:
                var serialized = JsonSerializer.SerializeToElement(raw, WireOptions);
                return ExtractFromJsonElement(serialized, images);
        }
    }

    private static (string Text, bool IsError, List<DataContent> Images) ExtractFromAiContents(
        IEnumerable<AIContent> contents,
        List<DataContent> images)
    {
        var lines = new List<string>();
        foreach (var item in contents)
        {
            if (item is TextContent text && !string.IsNullOrEmpty(text.Text))
            {
                lines.Add(text.Text);
            }
            else if (item is DataContent data && IsSupportedImageMime(data.MediaType) && images.Count < ChatAttachment.MaxPerMessage)
            {
                images.Add(data);
                lines.Add($"[image: {data.MediaType}, {data.Data.Length} bytes]");
            }
            else
            {
                lines.Add(JsonSerializer.Serialize(item, WireOptions));
            }
        }

        return (string.Join("\n", lines), false, images);
    }

    private static (string Text, bool IsError, List<DataContent> Images) ExtractFromJsonElement(
        JsonElement json,
        List<DataContent> images)
    {
        if (json.ValueKind == JsonValueKind.String)
        {
            return (json.GetString() ?? string.Empty, false, images);
        }

        // 识别标准 MCP CallToolResult：{ content: [{ type: "text"|"image", ... }], isError?: bool }
        if (json.ValueKind == JsonValueKind.Object
            && json.TryGetProperty("content", out var contentArr)
            && contentArr.ValueKind == JsonValueKind.Array)
        {
            var isError = json.TryGetProperty("isError", out var errProp) && errProp.ValueKind == JsonValueKind.True;
            var sb = new StringBuilder();
            foreach (var block in contentArr.EnumerateArray())
            {
                if (block.ValueKind != JsonValueKind.Object) continue;
                var type = block.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String
                    ? t.GetString()
                    : null;

                if (string.Equals(type, "text", StringComparison.OrdinalIgnoreCase)
                    && block.TryGetProperty("text", out var txt)
                    && txt.ValueKind == JsonValueKind.String)
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(txt.GetString());
                }
                else if (string.Equals(type, "image", StringComparison.OrdinalIgnoreCase)
                         && block.TryGetProperty("data", out var b64Prop)
                         && b64Prop.ValueKind == JsonValueKind.String)
                {
                    var mime = block.TryGetProperty("mimeType", out var mProp) && mProp.ValueKind == JsonValueKind.String
                        ? mProp.GetString() ?? "image/png"
                        : "image/png";
                    if (IsSupportedImageMime(mime)
                        && images.Count < ChatAttachment.MaxPerMessage
                        && TryDecodeBase64(b64Prop.GetString(), out var bytes))
                    {
                        images.Add(new DataContent(bytes, mime));
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append($"[image: {mime}, {bytes.Length} bytes]");
                    }
                }
                else
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(block.GetRawText());
                }
            }

            return (sb.ToString(), isError, images);
        }

        return (json.GetRawText(), false, images);
    }

    private static bool IsSupportedImageMime(string? mediaType)
        => !string.IsNullOrWhiteSpace(mediaType)
           && mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
           && !mediaType.Contains("svg", StringComparison.OrdinalIgnoreCase);

    private static bool TryDecodeBase64(string? raw, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            bytes = Convert.FromBase64String(raw.Trim());
            return bytes.Length > 0 && bytes.Length <= ChatAttachment.MaxBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
