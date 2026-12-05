using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using MafService.Application.Boundaries.Conversations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace MafService.Application.Agent;

/// <summary>
/// 一轮里的工具调用：按执行位置分发（前端工具转发回浏览器等回填，本地工具直接调），
/// 把事件、trace、回填消息都处理完。串行执行——并发会打乱 trace 顺序，而同轮工具本来就可能互相依赖。
/// </summary>
internal static class ToolCallExecutor
{
    // 工具输出上限：一次 rg / curl 就能吐出几十万字符，不截断会把上下文和账单一起打爆
    private const int MaxToolResultChars = 8_000;

    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    internal static async IAsyncEnumerable<ChatStreamEvent> ExecuteAsync(
        TurnTranscript transcript,
        IReadOnlyList<IChatTool> tools,
        bool supportsImageInput,
        ILogger logger,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        List<ChatMessage>? pendingImageMessages = null;

        foreach (var call in transcript.Calls)
        {
            var args = ToJson(call.Arguments);
            yield return ChatStreamEvents.ToolCall(call.CallId, call.Name, args);

            var outcome = await InvokeAsync(call, tools, logger, cancellationToken);

            var resultText = outcome.Result;
            if (!supportsImageInput && outcome.Attachments is { Count: > 0 })
            {
                resultText = $"{resultText}\n[注意：当前模型不支持多模态图片输入，已省略图片字节；请依据节点快照、pencil_check_layout 或 SVG 文本继续检查]";
            }

            yield return ChatStreamEvents.ToolResult(call.CallId, call.Name, resultText, outcome.ElapsedMs, outcome.Failed);
            transcript.Steps.Add(new ChatTraceStep("tool", null, call.Name, args, resultText, outcome.ElapsedMs, outcome.Failed));
            transcript.RecordToolResult(outcome.Failed);

            // 无论成功失败都要回填：缺了这条，模型下一轮会以为调用没发生
            transcript.Messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, resultText)]));

            // 工具产出的图片（截图）：tool 消息里只能放文本，image content 必须挂在用户消息上，
            // 且必须等本轮所有 tool 消息全部落齐后再统一追加，否则在并行多工具调用时会在 tool 序列中间插入 user 消息触发 400。
            if (supportsImageInput && outcome.Attachments is { Count: > 0 })
            {
                pendingImageMessages ??= [];
                pendingImageMessages.Add(new ChatMessage(ChatRole.User, BuildImageContents(call.Name, outcome.Attachments)));
            }
        }

        if (pendingImageMessages is not null)
        {
            transcript.Messages.AddRange(pendingImageMessages);
        }
    }

    private static List<AIContent> BuildImageContents(string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        var contents = new List<AIContent>(attachments.Count + 1)
        {
            new TextContent($"{toolName} 返回的图片：")
        };

        foreach (var attachment in attachments.Take(ChatAttachment.MaxPerMessage))
        {
            if (attachment.TryDecode() is { Length: > 0 } bytes)
            {
                contents.Add(new DataContent(bytes, attachment.MediaType));
            }
        }

        return contents;
    }

    private static async Task<ToolOutcome> InvokeAsync(
        FunctionCallContent call,
        IReadOnlyList<IChatTool> tools,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // 模型偶尔会幻觉出一个没注册的工具名。崩掉整轮把它变成用户看到的故障不值得，
            // 回一条失败结果它自己会换个做法
            var tool = tools.FirstOrDefault(candidate =>
                string.Equals(candidate.Definition.Name, call.Name, StringComparison.OrdinalIgnoreCase));

            if (tool is null)
            {
                return new ToolOutcome($"没有名为 {call.Name} 的工具，请改用已提供的工具", true, stopwatch.ElapsedMilliseconds);
            }

            if (tool is IClientTool clientTool)
            {
                var result = await clientTool.InvokeAsync(call.CallId, call.Arguments, cancellationToken);
                return new ToolOutcome(
                    ClipToolResult(result.Result),
                    result.Failed,
                    stopwatch.ElapsedMilliseconds,
                    result.Attachments);
            }

            if (tool.Definition is not AIFunction function)
            {
                throw new InvalidOperationException($"工具 {call.Name} 的定义不可调用");
            }

            var arguments = new AIFunctionArguments(call.Arguments ?? new Dictionary<string, object?>());
            var text = FormatResult(await function.InvokeAsync(arguments, cancellationToken));

            return new ToolOutcome(ClipToolResult(text), false, stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Tool {ToolName} failed", call.Name);
            return new ToolOutcome(ClipToolResult(exception.Message), true, stopwatch.ElapsedMilliseconds);
        }
    }

    private static string FormatResult(object? result) => result switch
    {
        null => string.Empty,
        string text => text,
        _ => JsonSerializer.Serialize(result, WireOptions)
    };

    private static string ClipToolResult(string result)
    {
        if (result.Length <= MaxToolResultChars)
        {
            return result;
        }

        var removed = result.Length - MaxToolResultChars;
        return $"{result[..MaxToolResultChars]}\n…[truncated {removed} chars]";
    }

    private static JsonElement? ToJson(IDictionary<string, object?>? arguments)
        => arguments is null || arguments.Count == 0
            ? null
            : JsonSerializer.SerializeToElement(arguments, WireOptions);

    private readonly record struct ToolOutcome(
        string Result,
        bool Failed,
        long ElapsedMs,
        IReadOnlyList<ChatAttachment>? Attachments = null);
}
