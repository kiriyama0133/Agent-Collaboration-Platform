using System.Runtime.CompilerServices;
using System.Text;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 请求预处理中间件：负责已熔断短路、先裁剪纯文本上下文再有界/去重注入工具截图、以及 Token 预算熔断。
/// </summary>
internal sealed class AgentContextPreparationMiddleware(
    IChatClient innerClient,
    AgentTurnState state,
    IChatMessageContextTrimmer contextTrimmer,
    ITokenEstimator tokenEstimator,
    IChatEventPublisher eventPublisher,
    int maxRetainedToolScreenshots = AgentContextPreparationMiddleware.DefaultMaxRetainedToolScreenshots) : DelegatingChatClient(innerClient)
{
    public const int DefaultMaxRetainedToolScreenshots = 2;

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (state.AbortedWithError) yield break;

        var prepared = PrepareMessages(messages, state, contextTrimmer, tokenEstimator, maxRetainedToolScreenshots, out var estimatedTokens);
        if (state.InputTokenBudget is > 0 && estimatedTokens > state.InputTokenBudget.Value)
        {
            if (state.TryTripCircuitBreaker())
            {
                await eventPublisher.PublishAsync(
                    ChatStreamEvents.Error(
                        "context_budget_exceeded",
                        $"本轮上下文约 {estimatedTokens} token，超出你设置的 {state.InputTokenBudget.Value} 预算上限"),
                    cancellationToken);
            }
            yield break;
        }

        await foreach (var update in InnerClient.GetStreamingResponseAsync(prepared, options, cancellationToken))
        {
            yield return update;
        }
    }

    internal static List<ChatMessage> PrepareMessages(
        IEnumerable<ChatMessage> source,
        AgentTurnState state,
        IChatMessageContextTrimmer contextTrimmer,
        ITokenEstimator tokenEstimator,
        int maxRetainedScreenshots,
        out int estimatedTokens)
    {
        var raw = source as List<ChatMessage> ?? source.ToList();
        var trimmed = contextTrimmer.Trim(raw, state.InputTokenBudget);
        var kept = trimmed.Messages;
        estimatedTokens = trimmed.EstimatedTokens;

        if (!state.HasToolImages || maxRetainedScreenshots <= 0)
        {
            return kept;
        }

        var candidates = CollectToolImageCandidates(kept, state);
        if (candidates.Count == 0)
        {
            return kept;
        }

        // 仅保留最新若干张工具截图，并在开启预算上限时按剩余额度从新到旧择优注入，避免截图挤掉关键文本历史
        var selected = SelectWithinCapAndBudget(candidates, maxRetainedScreenshots, state.InputTokenBudget, tokenEstimator, ref estimatedTokens);
        if (selected.Count == 0)
        {
            return kept;
        }

        return InjectSelectedImages(kept, selected);
    }

    private static List<(int MessageIndex, ChatMessage ImageMessage)> CollectToolImageCandidates(
        List<ChatMessage> messages,
        AgentTurnState state)
    {
        var list = new List<(int, ChatMessage)>();
        for (var i = 0; i < messages.Count; i++)
        {
            var msg = messages[i];
            if (msg.Role != ChatRole.Tool) continue;

            var alreadyHasAdjacentSynthetic = i + 1 < messages.Count
                && messages[i + 1].AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true;
            if (alreadyHasAdjacentSynthetic) continue;

            foreach (var content in msg.Contents)
            {
                if (content is FunctionResultContent fnRes
                    && !string.IsNullOrEmpty(fnRes.CallId)
                    && state.TryGetToolImages(fnRes.CallId, out var pendingImages))
                {
                    var syntheticImg = AgentMessageFactory.BuildSyntheticToolImageMessage(
                        pendingImages.ToolName,
                        pendingImages.Attachments);
                    list.Add((i, syntheticImg));
                }
            }
        }

        return list;
    }

    private static Dictionary<int, List<ChatMessage>> SelectWithinCapAndBudget(
        List<(int MessageIndex, ChatMessage ImageMessage)> candidates,
        int cap,
        int? budgetTokens,
        ITokenEstimator tokenEstimator,
        ref int currentTokens)
    {
        var selected = new Dictionary<int, List<ChatMessage>>();
        var taken = 0;

        for (var i = candidates.Count - 1; i >= 0 && taken < cap; i--)
        {
            var (msgIdx, img) = candidates[i];
            var imgTokens = tokenEstimator.Estimate(img);
            if (budgetTokens is > 0 && currentTokens + imgTokens > budgetTokens.Value)
            {
                continue;
            }

            if (!selected.TryGetValue(msgIdx, out var bucket))
            {
                bucket = [];
                selected[msgIdx] = bucket;
            }

            bucket.Insert(0, img);
            currentTokens += imgTokens;
            taken++;
        }

        return selected;
    }

    private static List<ChatMessage> InjectSelectedImages(
        List<ChatMessage> kept,
        Dictionary<int, List<ChatMessage>> selectedByIndex)
    {
        var result = new List<ChatMessage>(kept.Count + selectedByIndex.Count);
        for (var i = 0; i < kept.Count; i++)
        {
            result.Add(kept[i]);
            if (selectedByIndex.TryGetValue(i, out var images))
            {
                result.AddRange(images);
            }
        }

        return result;
    }
}

/// <summary>
/// 流式观测中间件：纯观测单轮模型输出，转发思维链增量、汇总 Token 用量并记录 thought 步骤。
/// </summary>
internal sealed class AgentStreamTelemetryMiddleware(
    IChatClient innerClient,
    AgentTurnState state,
    IChatEventPublisher eventPublisher) : DelegatingChatClient(innerClient)
{
    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var round = state.NextRound();
        var thought = new StringBuilder();
        var thoughtStarted = false;
        TokenUsage? roundUsage = null;

        await foreach (var update in InnerClient.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            foreach (var part in update.Contents)
            {
                if (part is TextReasoningContent reasoningPart && !string.IsNullOrEmpty(reasoningPart.Text))
                {
                    thought.Append(reasoningPart.Text);
                    await eventPublisher.PublishAsync(
                        thoughtStarted
                            ? ChatStreamEvents.ThoughtDelta(reasoningPart.Text)
                            : ChatStreamEvents.ThoughtStart(reasoningPart.Text),
                        cancellationToken);
                    thoughtStarted = true;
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

            yield return update;
        }

        if (thought.Length > 0)
        {
            state.AddStep(new ChatTraceStep("thought", thought.ToString(), null, null, null, 0, false));
        }

        if (roundUsage is not null)
        {
            state.AddUsage(roundUsage);
            await eventPublisher.PublishAsync(ChatStreamEvents.Usage(round, roundUsage), cancellationToken);
        }
    }
}
