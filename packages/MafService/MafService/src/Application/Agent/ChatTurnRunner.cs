using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using MafService.Application.Boundaries.Conversations;
using MafService.Application.Repositories;
using MafService.Application.Services;
using MafService.Domain.Conversations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace MafService.Application.Agent;

public sealed class ChatTurnRunner(
    IDynamicChatClient chatClient,
    IConversationTurnWriter turnWriter,
    IChatProviderAdapterResolver adapterResolver,
    IEnumerable<IChatTool> tools,
    ILogger<ChatTurnRunner> logger) : IChatTurnRunner
{
    // 工具回合上限：模型连续要工具时防止无限循环
    private const int MaxRounds = 4;

    // 工具输出上限：一次 rg / curl 就能吐出几十万字符，不截断会把上下文和账单一起打爆
    private const int MaxToolResultChars = 8_000;

    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    private readonly IDynamicChatClient _chatClient = chatClient ?? throw new ArgumentNullException(nameof(chatClient));
    private readonly IConversationTurnWriter _turnWriter = turnWriter ?? throw new ArgumentNullException(nameof(turnWriter));
    private readonly IChatProviderAdapterResolver _adapterResolver = adapterResolver ?? throw new ArgumentNullException(nameof(adapterResolver));
    private readonly IReadOnlyList<IChatTool> _tools = tools?.ToList() ?? throw new ArgumentNullException(nameof(tools));
    private readonly ILogger<ChatTurnRunner> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        Guid conversationId,
        string modelId,
        string endpoint,
        IReadOnlyList<ChatTurnMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var adapter = _adapterResolver.Resolve(endpoint, modelId);

        var trimmed = ChatContextWindow.Trim(BuildMessages(messages), adapter.InputTokenBudget);
        var chatMessages = trimmed.Messages;
        var droppedMessages = trimmed.DroppedMessages;

        if (droppedMessages > 0)
        {
            _logger.LogInformation(
                "Trimmed {Dropped} history messages to fit {Budget} token budget for conversation {ConversationId}",
                droppedMessages,
                adapter.InputTokenBudget,
                conversationId);
        }

        var definitions = _tools.Select(tool => (AITool)tool.Definition).ToList();
        var options = new ChatOptions
        {
            MaxOutputTokens = adapter.MaxOutputTokens,
            Tools = definitions.Count > 0 ? definitions : null
        };

        var steps = new List<ChatTraceStep>();
        var answer = new StringBuilder();
        var totalUsage = TokenUsage.Zero;
        var stopwatch = Stopwatch.StartNew();

        yield return ChatStreamEvents.TurnStarted(
            modelId,
            TokenEstimator.Estimate(chatMessages),
            adapter.InputTokenBudget,
            droppedMessages);

        for (var round = 0; round < MaxRounds; round++)
        {
            var calls = new List<FunctionCallContent>();
            var reasoning = new List<AIContent>();
            var thought = new StringBuilder();
            var thoughtStarted = false;
            TokenUsage? roundUsage = null;

            await foreach (var update in _chatClient.GetStreamingResponseAsync(chatMessages, options, cancellationToken))
            {
                foreach (var part in update.Contents)
                {
                    // 推理模型的思考过程（DeepSeek-R1 之类的 reasoning_content）单独成条，不混进正文
                    if (part is TextReasoningContent reasoningPart && !string.IsNullOrEmpty(reasoningPart.Text))
                    {
                        reasoning.Add(reasoningPart);
                        thought.Append(reasoningPart.Text);
                        yield return thoughtStarted
                            ? ChatStreamEvents.ThoughtDelta(reasoningPart.Text)
                            : ChatStreamEvents.ThoughtStart(reasoningPart.Text);
                        thoughtStarted = true;
                    }
                    else if (part is FunctionCallContent call)
                    {
                        calls.Add(call);
                    }
                    // 用量只在最后一个 chunk 里出现，也可能整条流都没有（兼容实现不认 stream_options）
                    else if (part is UsageContent { Details: { } details })
                    {
                        roundUsage = new TokenUsage(
                            (int)(details.InputTokenCount ?? 0),
                            (int)(details.OutputTokenCount ?? 0),
                            (int)(details.CachedInputTokenCount ?? 0),
                            (int)(details.ReasoningTokenCount ?? 0));
                    }
                }

                if (!string.IsNullOrEmpty(update.Text))
                {
                    answer.Append(update.Text);
                    yield return ChatStreamEvents.MessageDelta(update.Text);
                }
            }

            if (thought.Length > 0)
            {
                steps.Add(new ChatTraceStep("thought", thought.ToString(), null, null, null, 0, false));
            }

            if (roundUsage is not null)
            {
                totalUsage = totalUsage.Add(roundUsage);
                yield return ChatStreamEvents.Usage(round, roundUsage);
            }

            if (calls.Count == 0)
            {
                break;
            }

            // 模型的工具请求必须回填进上下文，否则下一轮它不知道自己在等哪些结果
            chatMessages.Add(new ChatMessage(ChatRole.Assistant, BuildAssistantEcho(calls, reasoning, adapter)));

            foreach (var call in calls)
            {
                var args = ToJson(call.Arguments);
                yield return ChatStreamEvents.ToolCall(call.CallId, call.Name, args);

                var elapsed = Stopwatch.StartNew();
                var failed = false;
                string result;

                try
                {
                    result = await InvokeAsync(call, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    failed = true;
                    result = exception.Message;
                    _logger.LogWarning(exception, "Tool {ToolName} failed", call.Name);
                }

                elapsed.Stop();
                result = ClipToolResult(result);

                yield return ChatStreamEvents.ToolResult(call.CallId, call.Name, result, elapsed.ElapsedMilliseconds, failed);
                steps.Add(new ChatTraceStep("tool", null, call.Name, args, result, elapsed.ElapsedMilliseconds, failed));

                chatMessages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, result)]));
            }

            // 工具结果把上下文撑起来了，下一轮发请求前再按预算收一次（最后一组永远保留，配对不会断）
            var next = ChatContextWindow.Trim(chatMessages, adapter.InputTokenBudget);
            chatMessages = next.Messages;
            droppedMessages += next.DroppedMessages;
        }

        stopwatch.Stop();
        yield return ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds);

        await _turnWriter.PersistTurnAsync(
            new ChatTurnRecord(
                conversationId,
                modelId,
                endpoint,
                "chat",
                messages.LastOrDefault(message => string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))?.Text ?? string.Empty,
                answer.ToString(),
                steps,
                totalUsage.IsEmpty ? null : totalUsage),
            cancellationToken);
    }

    private static List<ChatMessage> BuildMessages(IReadOnlyList<ChatTurnMessage> messages)
        => messages
            .Select(message => new ChatMessage(
                string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                    ? ChatRole.Assistant
                    : ChatRole.User,
                message.Text))
            .ToList();

    /// <summary>
    /// 思考块要不要回填由 provider 决定。要回填时必须用原始对象——它带着 provider 生成的签名，
    /// 重新拼一个 <see cref="TextReasoningContent"/> 会丢掉 ProtectedData，下一轮直接 400.
    /// </summary>
    private static List<AIContent> BuildAssistantEcho(
        List<FunctionCallContent> calls,
        List<AIContent> reasoning,
        IChatProviderAdapter adapter)
    {
        var contents = new List<AIContent>(calls.Count + reasoning.Count);

        if (adapter.RequiresReasoningEcho)
        {
            contents.AddRange(reasoning);
        }

        contents.AddRange(calls);
        return contents;
    }

    private static string ClipToolResult(string result)
    {
        if (result.Length <= MaxToolResultChars)
        {
            return result;
        }

        var removed = result.Length - MaxToolResultChars;
        return $"{result[..MaxToolResultChars]}\n…[truncated {removed} chars]";
    }

    private async Task<string> InvokeAsync(FunctionCallContent call, CancellationToken cancellationToken)
    {
        var tool = _tools.FirstOrDefault(candidate =>
            string.Equals(candidate.Definition.Name, call.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"模型请求了未注册的工具 {call.Name}");

        var arguments = new AIFunctionArguments(call.Arguments ?? new Dictionary<string, object?>());
        var result = await tool.Definition.InvokeAsync(arguments, cancellationToken);

        return result switch
        {
            null => string.Empty,
            string text => text,
            _ => JsonSerializer.Serialize(result, WireOptions)
        };
    }

    private static JsonElement? ToJson(IDictionary<string, object?>? arguments)
        => arguments is null || arguments.Count == 0
            ? null
            : JsonSerializer.SerializeToElement(arguments, WireOptions);
}
