// ============================================================================
// 【仅供底层原理学习参考 · 运行时未启用 (NOT ENABLED AT RUNTIME)】
//
// 本文件完整保留了迁移到 Microsoft Agent Framework (Microsoft.Agents.AI & Workflows) 之前，
// 直接基于底层 Microsoft.Extensions.AI (IChatClient) 手写的 OpenPencil 画布多轮工具循环。
// 仅供对照学习模型原始流式拆包、画布预览图合成多模态回传及空转熔断的底层原理。
//
// 当前生产运行时已切换至同级目录基于 ChatClientAgent + WorkflowBuilder 的 DesignTurnRunner.cs。
// ============================================================================

using System.ClientModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Maf.Design.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Design.Application.Classic;

/// <summary>【未启用 · 仅供原理学习】手写 IChatClient 循环版 OpenPencil 回合执行器。</summary>
public sealed class ClassicDesignTurnRunner(
    IAiClientProvider clientProvider,
    IAiSettings aiSettings,
    ISessionStore store,
    IClientToolBroker clientToolBroker,
    IContextWindowTrimmer contextTrimmer,
    ITokenEstimator tokenEstimator,
    ILogger<ClassicDesignTurnRunner> logger)
{
    public const int DefaultMaxRounds = 50;
    public const int MaxRoundsCeiling = 100;
    public const int MaxIdleRounds = 3;
    private const int MaxToolResultChars = 12_000;
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    public async IAsyncEnumerable<ChatStreamEvent> RunAsync(
        PreparedDesignTurn turn,
        string connectionId,
        int? requestedMaxRounds = null,
        int? requestedMaxContextTokens = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var maxRounds = requestedMaxRounds is > 0
            ? Math.Min(requestedMaxRounds.Value, MaxRoundsCeiling)
            : DefaultMaxRounds;

        var config = aiSettings.Current;
        var model = config.ModelId;
        var client = clientProvider.CreateClient(config);
        var adapter = clientProvider.ResolveAdapter(config.Endpoint, model);
        var effectiveBudget = requestedMaxContextTokens is > 0
            ? requestedMaxContextTokens
            : adapter.InputTokenBudget is > 0
                ? adapter.InputTokenBudget
                : null;

        var activeTools = clientToolBroker.Resolve(connectionId, turn.CanvasId);
        var options = new ChatOptions
        {
            MaxOutputTokens = adapter.MaxOutputTokens,
            Tools = activeTools.Count > 0 ? activeTools.Select(t => t.Definition).ToList() : null
        };

        var trimmed = contextTrimmer.Trim(BuildMessages(turn.Messages), effectiveBudget);
        var messages = trimmed.Messages;
        var steps = new List<ChatTraceStep>();
        var answer = new StringBuilder();
        var totalUsage = TokenUsage.Zero;
        var idleRounds = 0;

        yield return ChatStreamEvents.TurnStarted(model, trimmed.EstimatedTokens, effectiveBudget, trimmed.DroppedMessages);

        var stopwatch = Stopwatch.StartNew();
        var abortedWithError = false;

        for (var round = 0; round < maxRounds; round++)
        {
            if (effectiveBudget is > 0)
            {
                var estimated = tokenEstimator.Estimate(messages);
                if (estimated > effectiveBudget.Value)
                {
                    abortedWithError = true;
                    yield return ChatStreamEvents.Error(
                        "context_budget_exceeded",
                        $"本轮上下文约 {estimated} token，超出你设置的 {effectiveBudget.Value} 预算上限");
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

            var echo = new List<AIContent>(calls.Count + reasoning.Count);
            if (adapter.RequiresReasoningEcho) echo.AddRange(reasoning);
            echo.AddRange(calls);
            messages.Add(new ChatMessage(ChatRole.Assistant, echo));

            var failedCalls = 0;
            var succeededCalls = 0;
            List<ChatMessage>? pendingImageMessages = null;

            foreach (var call in calls)
            {
                var argsJson = call.Arguments is { Count: > 0 } ? JsonSerializer.SerializeToElement(call.Arguments, WireOptions) : (JsonElement?)null;
                yield return ChatStreamEvents.ToolCall(call.CallId, call.Name, argsJson);

                var outcome = await InvokeToolAsync(call, activeTools, cancellationToken);
                var resultText = outcome.Result;

                yield return ChatStreamEvents.ToolResult(call.CallId, call.Name, resultText, outcome.ElapsedMs, outcome.Failed);
                steps.Add(new ChatTraceStep("tool", null, call.Name, argsJson, resultText, outcome.ElapsedMs, outcome.Failed));
                messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, resultText)]));

                if (outcome.Failed) failedCalls++;
                else succeededCalls++;

                if (outcome.Attachments is { Count: > 0 })
                {
                    pendingImageMessages ??= [];
                    pendingImageMessages.Add(BuildSyntheticToolImageMessage(call.Name, outcome.Attachments));
                }
            }

            if (pendingImageMessages is not null)
            {
                messages.AddRange(pendingImageMessages);
            }

            idleRounds = failedCalls > 0 && succeededCalls == 0 ? idleRounds + 1 : 0;
            if (idleRounds >= MaxIdleRounds)
            {
                abortedWithError = true;
                yield return ChatStreamEvents.Error("tool_stuck", $"连续 {MaxIdleRounds} 轮画布工具调用全部失败，本轮已中止");
                break;
            }

            if (round == maxRounds - 1)
            {
                abortedWithError = true;
                yield return ChatStreamEvents.Error("tool_round_limit_reached", $"工具调用已达 {maxRounds} 轮上限，本轮已中止");
                break;
            }

            messages = contextTrimmer.Trim(messages, effectiveBudget).Messages;
        }

        stopwatch.Stop();
        if (!abortedWithError)
        {
            yield return ChatStreamEvents.TurnFinished(stopwatch.ElapsedMilliseconds);
        }

        var question = turn.Messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));
        var persistError = await TryPersistAsync(new DesignTurnPersistRecord(
            turn.ConversationId,
            turn.CanvasId,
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

    private static ChatMessage BuildSyntheticToolImageMessage(string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        var contents = new List<AIContent>(attachments.Count + 1)
        {
            new TextContent($"{toolName} 返回的画布预览图片：")
        };

        foreach (var attachment in attachments.Take(ChatAttachment.MaxPerMessage))
        {
            if (attachment.TryDecode() is { Length: > 0 } bytes)
            {
                contents.Add(new DataContent(bytes, attachment.MediaType));
            }
        }

        return new ChatMessage(ChatRole.User, contents)
        {
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                [ContextMetadataKeys.SyntheticImageFlag] = true
            }
        };
    }

    private async Task<string?> TryPersistAsync(DesignTurnPersistRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await store.PersistTurnAsync(record, cancellationToken);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist design turn for {ConversationId}", record.ConversationId);
            return "回复已生成，但写入本地数据库失败";
        }
    }

    private async Task<ToolOutcome> InvokeToolAsync(
        FunctionCallContent call,
        IReadOnlyList<IClientTool> tools,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var tool = tools.FirstOrDefault(t => string.Equals(t.Definition.Name, call.Name, StringComparison.OrdinalIgnoreCase));
            if (tool is null)
            {
                return new ToolOutcome($"没有名为 {call.Name} 的画布工具，请改用已注册的 pencil_* 工具", true, sw.ElapsedMilliseconds);
            }

            var clientResult = await tool.InvokeAsync(call.CallId, call.Arguments, cancellationToken);
            return new ToolOutcome(Clip(clientResult.Result), clientResult.Failed, sw.ElapsedMilliseconds, clientResult.Attachments);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Design tool {ToolName} failed", call.Name);
            return new ToolOutcome(Clip(ex.Message), true, sw.ElapsedMilliseconds);
        }
    }

    private static string Clip(string text)
        => text.Length <= MaxToolResultChars ? text : $"{text[..MaxToolResultChars]}\n…[truncated {text.Length - MaxToolResultChars} chars]";

    private static List<ChatMessage> BuildMessages(IReadOnlyList<TurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    private static List<AIContent> BuildContents(TurnMessage message)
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

    private readonly record struct ToolOutcome(
        string Result,
        bool Failed,
        long ElapsedMs,
        IReadOnlyList<ChatAttachment>? Attachments = null);
}
