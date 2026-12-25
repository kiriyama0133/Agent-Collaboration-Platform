using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Maf.Chat.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Chat.Application;

/// <summary>
/// Chat 请求预处理中间件：负责已熔断短路、先裁剪纯文本上下文再有界注入工具图像、以及 Token 预算熔断。
/// </summary>
internal sealed class ChatContextPreparationMiddleware(
    IChatClient innerClient,
    ChatTurnState state,
    IContextWindowTrimmer contextTrimmer,
    ITokenEstimator tokenEstimator,
    ChannelWriter<ChatStreamEvent> writer,
    int maxRetainedToolScreenshots = ChatContextPreparationMiddleware.DefaultMaxRetainedToolScreenshots) : DelegatingChatClient(innerClient)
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
                await writer.WriteAsync(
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

    private static List<ChatMessage> PrepareMessages(
        IEnumerable<ChatMessage> source,
        ChatTurnState state,
        IContextWindowTrimmer contextTrimmer,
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

        var candidates = new List<(int MessageIndex, ChatMessage ImageMessage)>();
        for (var i = 0; i < kept.Count; i++)
        {
            var msg = kept[i];
            if (msg.Role != ChatRole.Tool) continue;

            var alreadyHasAdjacentSynthetic = i + 1 < kept.Count
                && kept[i + 1].AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true;
            if (alreadyHasAdjacentSynthetic) continue;

            foreach (var content in msg.Contents)
            {
                if (content is FunctionResultContent fnRes
                    && !string.IsNullOrEmpty(fnRes.CallId)
                    && state.TryGetToolImage(fnRes.CallId, out var syntheticImg))
                {
                    candidates.Add((i, syntheticImg));
                }
            }
        }

        if (candidates.Count == 0) return kept;

        var selected = new Dictionary<int, List<ChatMessage>>();
        var taken = 0;
        for (var i = candidates.Count - 1; i >= 0 && taken < maxRetainedScreenshots; i--)
        {
            var (msgIdx, img) = candidates[i];
            var imgTokens = tokenEstimator.Estimate(img);
            if (state.InputTokenBudget is > 0 && estimatedTokens + imgTokens > state.InputTokenBudget.Value)
            {
                continue;
            }

            if (!selected.TryGetValue(msgIdx, out var bucket))
            {
                bucket = [];
                selected[msgIdx] = bucket;
            }

            bucket.Insert(0, img);
            estimatedTokens += imgTokens;
            taken++;
        }

        if (selected.Count == 0) return kept;

        var result = new List<ChatMessage>(kept.Count + selected.Count);
        for (var i = 0; i < kept.Count; i++)
        {
            result.Add(kept[i]);
            if (selected.TryGetValue(i, out var images))
            {
                result.AddRange(images);
            }
        }

        return result;
    }
}

/// <summary>
/// Chat 流式观测中间件：转发思维链增量、汇总 Token 用量并记录 thought 步骤。
/// </summary>
internal sealed class ChatStreamTelemetryMiddleware(
    IChatClient innerClient,
    ChatTurnState state,
    ChannelWriter<ChatStreamEvent> writer) : DelegatingChatClient(innerClient)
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
                    await writer.WriteAsync(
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
            await writer.WriteAsync(ChatStreamEvents.Usage(round, roundUsage), cancellationToken);
        }
    }
}
