using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// 单轮会话执行的线程安全状态容器（支持 <see cref="FunctionInvokingChatClient"/> 并行调用多个工具）。
/// </summary>
internal sealed class AgentTurnState(
    ProviderAdapter adapter,
    int? inputTokenBudget,
    int maxRounds)
{
    private readonly Lock _stepsGate = new();
    private readonly Lock _usageGate = new();
    private int _round;
    private int _consecutiveFailedTools;
    private int _abortedWithError;
    private TokenUsage _totalUsage = TokenUsage.Zero;

    public ProviderAdapter Adapter { get; } = adapter;
    public int? InputTokenBudget { get; } = inputTokenBudget;
    public int MaxRounds { get; } = maxRounds;
    public StringBuilder Answer { get; } = new();
    public ConcurrentDictionary<string, ChatMessage> ToolImagesByCallId { get; } = new(StringComparer.Ordinal);

    public bool AbortedWithError => Volatile.Read(ref _abortedWithError) != 0;

    public int NextRound() => Interlocked.Increment(ref _round) - 1;

    public void MarkAborted() => Interlocked.Exchange(ref _abortedWithError, 1);

    private readonly List<ChatTraceStep> _steps = [];

    public void AddStep(ChatTraceStep step)
    {
        lock (_stepsGate) _steps.Add(step);
    }

    public IReadOnlyList<ChatTraceStep> SnapshotSteps()
    {
        lock (_stepsGate) return [.. _steps];
    }

    public void AddUsage(TokenUsage usage)
    {
        lock (_usageGate) _totalUsage = _totalUsage.Add(usage);
    }

    public TokenUsage? GetTotalUsageOrNull()
    {
        lock (_usageGate) return _totalUsage.IsEmpty ? null : _totalUsage;
    }

    /// <summary>记录单次工具成功/失败，返回是否刚好触发连续失败熔断阈值（仅首次跨越阈值时返回 true）。</summary>
    public bool RecordToolOutcomeAndCheckStuck(bool failed, int maxIdleRounds)
    {
        if (!failed)
        {
            Interlocked.Exchange(ref _consecutiveFailedTools, 0);
            return false;
        }

        var count = Interlocked.Increment(ref _consecutiveFailedTools);
        if (count >= maxIdleRounds && Interlocked.CompareExchange(ref _abortedWithError, 1, 0) == 0)
        {
            return true;
        }

        return false;
    }

    public void ResetRoundCountersForNextPhase()
    {
        Interlocked.Exchange(ref _round, 0);
        Interlocked.Exchange(ref _consecutiveFailedTools, 0);
    }
}

/// <summary>
/// 消息与多模态内容组装辅助器。
/// </summary>
internal static class AgentMessageFactory
{
    public static List<ChatMessage> BuildMessages(IReadOnlyList<TurnMessage> messages)
        => messages.Select(m => new ChatMessage(
            string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant : ChatRole.User,
            BuildContents(m))).ToList();

    public static ChatMessage BuildSyntheticToolImageMessage(string toolName, IReadOnlyList<ChatAttachment> attachments)
    {
        var images = new List<DataContent>(attachments.Count);
        foreach (var attachment in attachments.Take(ChatAttachment.MaxPerMessage))
        {
            if (attachment.TryDecode() is { Length: > 0 } bytes)
            {
                images.Add(new DataContent(bytes, attachment.MediaType));
            }
        }

        return BuildSyntheticDataImagesMessage(toolName, images);
    }

    public static ChatMessage BuildSyntheticDataImagesMessage(string toolName, IReadOnlyList<DataContent> images)
    {
        var contents = new List<AIContent>(images.Count + 1)
        {
            new TextContent($"{toolName} 返回的图片：")
        };

        foreach (var image in images.Take(ChatAttachment.MaxPerMessage))
        {
            contents.Add(image);
        }

        return new ChatMessage(ChatRole.User, contents)
        {
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                [AgentContextWindow.SyntheticImageFlag] = true
            }
        };
    }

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
}

/// <summary>
/// 拦截每一轮发往上游模型的流式请求：负责注入工具截图、上下文预算检查、思维链事件流转发与 Token 用量统计。
/// </summary>
internal sealed class AgentStreamingMiddleware(
    IChatClient innerClient,
    AgentTurnState state,
    ChannelWriter<ChatStreamEvent> writer) : DelegatingChatClient(innerClient)
{
    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var round = state.NextRound();
        var expanded = InjectToolScreenshots(messages, state);
        var trimmed = AgentContextWindow.Trim(expanded, state.InputTokenBudget).Messages;
        if (state.InputTokenBudget is > 0)
        {
            var estimated = TokenEstimator.Estimate(trimmed);
            if (estimated > state.InputTokenBudget.Value)
            {
                state.MarkAborted();
                await writer.WriteAsync(
                    ChatStreamEvents.Error("context_budget_exceeded", $"本轮上下文约 {estimated} token，超出你设置的 {state.InputTokenBudget.Value} 预算上限"),
                    cancellationToken);
                yield break;
            }
        }

        var thought = new StringBuilder();
        var thoughtStarted = false;
        TokenUsage? roundUsage = null;

        await foreach (var update in InnerClient.GetStreamingResponseAsync(trimmed, options, cancellationToken))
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

    private static List<ChatMessage> InjectToolScreenshots(IEnumerable<ChatMessage> source, AgentTurnState state)
    {
        var result = new List<ChatMessage>();
        foreach (var msg in source)
        {
            result.Add(msg);
            if (msg.Role != ChatRole.Tool || state.ToolImagesByCallId.IsEmpty)
            {
                continue;
            }

            foreach (var content in msg.Contents)
            {
                if (content is FunctionResultContent fnRes
                    && !string.IsNullOrEmpty(fnRes.CallId)
                    && state.ToolImagesByCallId.TryGetValue(fnRes.CallId, out var syntheticImg))
                {
                    result.Add(syntheticImg);
                }
            }
        }

        return result;
    }
}
