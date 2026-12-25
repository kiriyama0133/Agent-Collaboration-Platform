// ============================================================================
// 【仅供底层原理学习参考 · 运行时未启用 (NOT ENABLED AT RUNTIME)】
//
// 本文件完整保留了迁移到 Microsoft Agent Framework (Microsoft.Agents.AI) 之前，
// 直接基于底层 Microsoft.Extensions.AI (IChatClient) 手写的多轮对话与工具调用循环。
// 你可以阅读此文件了解：
//   1. 模型流式块 (TextReasoningContent / FunctionCallContent / UsageContent) 的原始拆包；
//   2. 推理模型思维链回传 (RequiresReasoningEcho) 与 tool_result 消息配对协议；
//   3. 多模态图片 DataContent 构造及上游 400 自动降级纯文本的底层状态机。
//
// 当前生产运行时已切换至同级目录基于 ChatClientAgent 的 ChatTurnRunner.cs。
// ============================================================================

using System.ClientModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Maf.Chat.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Chat.Application.Classic;

/// <summary>【未启用 · 仅供原理学习】手写 IChatClient 循环版 Chat 回合执行器。</summary>
public sealed class ClassicChatTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    IConversationStore store,
    IEnumerable<IServerTool> serverTools,
    IContextWindowTrimmer contextTrimmer,
    ITokenEstimator tokenEstimator,
    ILogger<ClassicChatTurnRunner> logger)
{
    private const int MaxChatRounds = 4;
    private const int MaxToolResultChars = 8_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    private readonly IReadOnlyList<IServerTool> _tools = serverTools.ToList();

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedChatTurn turn,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var config = aiSettings.Current;
        var model = config.ModelId;
        var client = clientProvider.CreateClient(config);
        var adapter = clientProvider.ResolveAdapter(config.Endpoint, model);
        var activeTools = _tools.Where(t => t.IsAvailable).ToList();

        var options = new ChatOptions
        {
            MaxOutputTokens = adapter.MaxOutputTokens,
            Tools = activeTools.Count > 0 ? activeTools.Select(t => t.Definition).ToList() : null
        };

        var trimmed = contextTrimmer.Trim(BuildMessages(turn.Messages), adapter.InputTokenBudget);
        var messages = trimmed.Messages;
        var steps = new List<ChatTraceStep>();
        var answer = new StringBuilder();
        var totalUsage = TokenUsage.Zero;

        yield return ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, adapter.InputTokenBudget, trimmed.DroppedMessages);

        var stopwatch = Stopwatch.StartNew();
        var abortedWithError = false;

        for (var round = 0; round < MaxChatRounds; round++)
        {
            if (adapter.InputTokenBudget is > 0)
            {
                var estimated = tokenEstimator.Estimate(messages);
                if (estimated > adapter.InputTokenBudget.Value)
                {
                    abortedWithError = true;
                    yield return ChatStreamEvents.Error(
                        "context_budget_exceeded",
                        $"本轮上下文约 {estimated} token，超出 {adapter.InputTokenBudget.Value} 的预算上限");
                    break;
                }
            }

            var calls = new List<FunctionCallContent>();
            var reasoning = new List<AIContent>();
            var thought = new StringBuilder();
            var thoughtStarted = false;
            TokenUsage? roundUsage = null;

            await foreach (var update in client.GetStreamingResponseAsync(messages, options, cancellationToken))
            {
                foreach (var part in update.Contents)
                {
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

            if (calls.Count == 0) break;

            if (round == MaxChatRounds - 1)
            {
                abortedWithError = true;
                yield return ChatStreamEvents.Error("tool_round_limit_reached", $"工具调用已达 {MaxChatRounds} 轮上限，本轮中止");
                break;
            }

            var echo = new List<AIContent>(calls.Count + reasoning.Count);
            if (adapter.RequiresReasoningEcho) echo.AddRange(reasoning);
            echo.AddRange(calls);
            messages.Add(new ChatMessage(ChatRole.Assistant, echo));

            foreach (var call in calls)
            {
                var argsJson = call.Arguments is { Count: > 0 } ? JsonSerializer.SerializeToElement(call.Arguments, WireOptions) : (JsonElement?)null;
                yield return ChatStreamEvents.ToolCall(call.CallId, call.Name, argsJson);

                var (resultText, elapsedMs, failed) = await InvokeServerToolAsync(call, activeTools, cancellationToken);
                yield return ChatStreamEvents.ToolResult(call.CallId, call.Name, resultText, elapsedMs, failed);

                steps.Add(new ChatTraceStep("tool", null, call.Name, argsJson, resultText, elapsedMs, failed));
                messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, resultText)]));
            }

            messages = contextTrimmer.Trim(messages, adapter.InputTokenBudget).Messages;
        }

        stopwatch.Stop();
        if (!abortedWithError)
        {
            yield return ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds);
        }

        var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
        var persistError = await TryPersistAsync(new ChatTurnPersistRecord(
            turn.ConversationId,
            model,
            question?.Text ?? string.Empty,
            answer.ToString(),
            steps,
            totalUsage.IsEmpty ? null : totalUsage,
            question?.Attachments), cancellationToken);

        if (persistError is not null)
        {
            yield return ChatStreamEvents.Error("database_error", persistError);
        }
        else
        {
            yield return ChatStreamEvents.ConversationsChanged();
        }
    }

    private async Task<string?> TryPersistAsync(ChatTurnPersistRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await store.PersistTurnAsync(record, cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist chat turn for {ConversationId}", record.ConversationId);
            return "回复已生成，但写入本地数据库失败";
        }
    }

    private async Task<(string Result, long ElapsedMs, bool Failed)> InvokeServerToolAsync(
        FunctionCallContent call,
        IReadOnlyList<IServerTool> tools,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var tool = tools.FirstOrDefault(t => string.Equals(t.Definition.Name, call.Name, StringComparison.OrdinalIgnoreCase));
            if (tool?.Definition is not AIFunction function)
            {
                return ($"没有名为 {call.Name} 的工具", sw.ElapsedMilliseconds, true);
            }

            var args = new AIFunctionArguments(call.Arguments ?? new Dictionary<string, object?>());
            var raw = await function.InvokeAsync(args, cancellationToken);
            var text = raw switch
            {
                null => string.Empty,
                string str => str,
                _ => JsonSerializer.Serialize(raw, WireOptions)
            };

            return (Clip(text), sw.ElapsedMilliseconds, false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Server tool {ToolName} failed", call.Name);
            return (Clip(ex.Message), sw.ElapsedMilliseconds, true);
        }
    }

    private static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    private static List<ChatMessage> BuildMessages(IReadOnlyList<ChatTurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    private static List<AIContent> BuildContents(ChatTurnMessage message)
    {
        var contents = new List<AIContent>(1 + (message.Attachments?.Count ?? 0));
        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            contents.Add(new TextContent(message.Text));
        }

        if (message.Attachments is { Count: > 0 })
        {
            foreach (var attachment in message.Attachments)
            {
                if (attachment.TryDecode() is { Length: > 0 } bytes)
                {
                    contents.Add(new DataContent(bytes, attachment.MediaType));
                }
            }
        }

        if (contents.Count == 0)
        {
            contents.Add(new TextContent(string.Empty));
        }

        return contents;
    }
}
