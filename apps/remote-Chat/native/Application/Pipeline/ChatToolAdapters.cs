using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Maf.Chat.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Chat.Application;

/// <summary>
/// 将 Chat 服务端工具与 Native MCP 工具适配为带事件追踪与多模态图像提取的 <see cref="AITool"/>。
/// </summary>
internal static class ChatToolAdapters
{
    public const int MaxToolResultChars = 16_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    public static List<AITool> WrapAll(
        IEnumerable<AIFunction> functions,
        IReadOnlyList<IClientChatTool> clientTools,
        ChatTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger)
    {
        var wrapped = functions
            .Select(fn => (AITool)new TracingServerAIFunction(fn, state, writer, logger))
            .ToList();
        foreach (var clientTool in clientTools)
        {
            wrapped.Add(new InvocableClientAIFunction(clientTool, state, writer, logger));
        }
        return wrapped;
    }

    private sealed class InvocableClientAIFunction(
        IClientChatTool clientTool,
        ChatTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger) : AIFunction
    {
        public override string Name => clientTool.Name;
        public override string Description => clientTool.Description;
        public override JsonElement JsonSchema => clientTool.Parameters;

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var callId = FunctionInvokingChatClient.CurrentContext?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await writer.WriteAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var dict = arguments.Count > 0
                    ? arguments.ToDictionary(kv => kv.Key, kv => kv.Value)
                    : (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>();

                var outcome = await clientTool.ExecuteAsync(callId, dict, cancellationToken);
                if (outcome.Attachments is { Count: > 0 })
                {
                    var images = new List<DataContent>();
                    foreach (var att in outcome.Attachments)
                    {
                        if (att.TryDecode() is { Length: > 0 } bytes)
                        {
                            images.Add(new DataContent(bytes, att.MediaType));
                        }
                    }
                    if (images.Count > 0)
                    {
                        state.RecordToolImage(callId, ChatMessageFactory.BuildSyntheticDataImagesMessage(Name, images));
                    }
                }

                var clipped = Clip(outcome.Result);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, outcome.Failed), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, outcome.Failed));
                return clipped;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Client tool {ToolName} failed", Name);
                var clipped = Clip(ex.Message);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, true));
                return clipped;
            }
        }
    }

    public static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    private sealed class TracingServerAIFunction(
        AIFunction inner,
        ChatTurnState state,
        ChannelWriter<ChatStreamEvent> writer,
        ILogger logger) : DelegatingAIFunction(inner)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var callId = FunctionInvokingChatClient.CurrentContext?.CallContent.CallId ?? Guid.NewGuid().ToString("N");
            var argsJson = arguments.Count > 0
                ? JsonSerializer.SerializeToElement(arguments, WireOptions)
                : (JsonElement?)null;

            await writer.WriteAsync(ChatStreamEvents.ToolCall(callId, Name, argsJson), cancellationToken);
            var sw = Stopwatch.StartNew();
            try
            {
                var raw = await base.InvokeCoreAsync(arguments, cancellationToken);
                var (text, isError, images) = ExtractServerToolOutput(raw);
                if (images.Count > 0)
                {
                    state.RecordToolImage(callId, ChatMessageFactory.BuildSyntheticDataImagesMessage(Name, images));
                }

                var clipped = Clip(text);
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, isError), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, isError));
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
                await writer.WriteAsync(ChatStreamEvents.ToolResult(callId, Name, clipped, sw.ElapsedMilliseconds, true), cancellationToken);
                state.AddStep(new ChatTraceStep("tool", null, Name, argsJson, clipped, sw.ElapsedMilliseconds, true));
                return clipped;
            }
        }
    }

    private static (string Text, bool IsError, List<DataContent> Images) ExtractServerToolOutput(object? raw)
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
