#pragma warning disable MAAI001
using System.Collections.Concurrent;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Agents.AI.Compaction;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基于 Microsoft Agent Framework (<see cref="SummarizationCompactionStrategy"/> &amp; <see cref="CompactionMessageIndex"/>)
/// 的基础设施层会话摘要适配器：
/// - 复用 MAF 原生分组逻辑（完整保留 <see cref="CompactionGroupKind.ToolCall"/> 原子组与 <see cref="CompactionGroupKind.Summary"/> 增量摘要）
/// - 精确映射被压缩分组对应的最高原始消息序号 <c>CoveredThroughSequence</c>（不依赖 <c>LastSequence</c>）
/// - 无单回合可变状态；按不可变模型配置键复用 <see cref="IChatClient"/> 实例
/// </summary>
public sealed class MafConversationSummarizer(
    IAiClientProvider clientProvider,
    IAiSettings primaryAiSettings,
    ISummaryAiSettings summaryAiSettings,
    ITokenEstimator tokenEstimator,
    ILogger<MafConversationSummarizer> logger) : IConversationSummarizer
{
    private const int MaxCachedClients = 4;

    private readonly ConcurrentDictionary<AiConfigKey, IChatClient> _clientCache = new();

    public string ResolveSummaryModelId(ContextOptionsDto? contextOptions)
        => ResolveAiConfig(contextOptions).ModelId;

    public int EstimateContextTokens(
        IReadOnlyList<TurnMessage> messages,
        int systemAndToolOverheadTokens = 0,
        int reservedOutputTokens = 0)
    {
        var sdkMessages = AgentMessageFactory.BuildMessages(messages);
        return tokenEstimator.Estimate(sdkMessages)
            + Math.Max(0, systemAndToolOverheadTokens)
            + Math.Max(0, reservedOutputTokens);
    }

    public async Task<SummarizationOutcome> SummarizeAsync(
        SummarizationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.UnsummarizedMessages.Count == 0)
        {
            return new SummarizationOutcome(false, null, request.ExistingSummary?.ThroughSequence ?? 0, null, 0);
        }

        var summaryAiConfig = ResolveAiConfig(request.ContextOptions);
        var chatClient = GetOrCreateChatClient(summaryAiConfig);

        var (sdkMessages, existingSummaryMsg, sequenceByMessage) = BuildCompactionInput(
            request.ExistingSummary,
            request.UnsummarizedMessages);

        var strategy = new SummarizationCompactionStrategy(
            chatClient: chatClient,
            trigger: CompactionTriggers.Always,
            minimumPreservedGroups: Math.Max(1, request.MinimumPreservedGroups),
            summarizationPrompt: string.IsNullOrWhiteSpace(request.CustomPrompt) ? null : request.CustomPrompt);

        var reduced = (await strategy.AsChatReducer().ReduceAsync(sdkMessages, cancellationToken)).ToList();

        var summaryText = ExtractSummaryText(reduced, existingSummaryMsg, sequenceByMessage);
        var coveredThrough = ExtractCoveredThroughSequence(reduced, sequenceByMessage);

        if (string.IsNullOrWhiteSpace(summaryText) || coveredThrough <= (request.ExistingSummary?.ThroughSequence ?? 0))
        {
            return new SummarizationOutcome(
                false,
                null,
                request.ExistingSummary?.ThroughSequence ?? 0,
                summaryAiConfig.ModelId,
                0);
        }

        var estimatedSummaryTokens = tokenEstimator.EstimateText(summaryText);
        logger.LogInformation(
            "Compacted conversation through sequence {ThroughSequence} using {ModelId} ({SummaryTokens} tokens).",
            coveredThrough,
            summaryAiConfig.ModelId,
            estimatedSummaryTokens);

        return new SummarizationOutcome(
            Summarized: true,
            SummaryContent: summaryText.Trim(),
            CoveredThroughSequence: coveredThrough,
            ModelId: summaryAiConfig.ModelId,
            EstimatedSummaryTokens: estimatedSummaryTokens);
    }

    internal AiConfig ResolveAiConfig(ContextOptionsDto? options)
    {
        var primary = primaryAiSettings.Current;
        var summary = summaryAiSettings.Current;

        var requestedMode = options?.SummaryModelMode;
        var wantsCustom = string.Equals(requestedMode, SummaryModelModes.Custom, StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(options?.SummaryProviderId)
                && !string.Equals(requestedMode, SummaryModelModes.FollowPrimary, StringComparison.OrdinalIgnoreCase))
            || (string.IsNullOrWhiteSpace(requestedMode) && summary.IsCustom);

        if (!wantsCustom)
        {
            // FollowPrimaryModel 模式：允许在已配置主模型的前提下使用主模型（若前端显式传了不同 ModelId 且为空则忽略）
            if (!string.IsNullOrWhiteSpace(options?.SummaryModelId)
                && string.IsNullOrWhiteSpace(requestedMode))
            {
                return primary with { ModelId = options.SummaryModelId.Trim() };
            }

            return primary;
        }

        if (!summary.HasCustomCredentials)
        {
            throw new InputValidationException("已启用自定义摘要模型，但尚未在设置中配置有效的服务商端点、模型 ID 与 API Key");
        }

        var modelId = !string.IsNullOrWhiteSpace(options?.SummaryModelId)
            ? options.SummaryModelId.Trim()
            : summary.ModelId;

        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new InputValidationException("自定义摘要模型 ID 不能为空");
        }

        return new AiConfig(summary.Endpoint, summary.ApiKey, modelId, summary.NetworkTimeout);
    }

    private IChatClient GetOrCreateChatClient(AiConfig config)
    {
        var key = new AiConfigKey(
            config.Endpoint,
            config.ApiKey,
            config.ModelId,
            config.NetworkTimeout?.Ticks ?? 0);

        if (_clientCache.TryGetValue(key, out var existing))
        {
            return existing;
        }

        if (_clientCache.Count >= MaxCachedClients)
        {
            _clientCache.Clear();
        }

        var created = clientProvider.CreateClient(config);
        return _clientCache.GetOrAdd(key, created);
    }

    private static (List<ChatMessage> Messages, ChatMessage? ExistingSummaryMessage, Dictionary<ChatMessage, long> SequenceMap) BuildCompactionInput(
        ConversationSummaryDto? existingSummary,
        IReadOnlyList<TurnMessage> unsummarizedMessages)
    {
        var messages = new List<ChatMessage>(unsummarizedMessages.Count + (existingSummary is not null ? 1 : 0));
        var sequenceMap = new Dictionary<ChatMessage, long>(ReferenceEqualityComparer.Instance);
        ChatMessage? existingSummaryMsg = null;

        if (existingSummary is not null && !string.IsNullOrWhiteSpace(existingSummary.Content))
        {
            existingSummaryMsg = CreateSummaryChatMessage(existingSummary.Content);
            messages.Add(existingSummaryMsg);
        }

        foreach (var turnMsg in unsummarizedMessages)
        {
            if (turnMsg.IsSummary) continue;
            var sdkMsg = AgentMessageFactory.BuildMessage(turnMsg);
            messages.Add(sdkMsg);
            if (turnMsg.Sequence is { } seq && seq > 0)
            {
                sequenceMap[sdkMsg] = seq;
            }
        }

        return (messages, existingSummaryMsg, sequenceMap);
    }

    private static ChatMessage CreateSummaryChatMessage(string content)
        => new(ChatRole.Assistant, content)
        {
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                [CompactionMessageGroup.SummaryPropertyKey] = true
            }
        };

    private static string? ExtractSummaryText(
        IReadOnlyList<ChatMessage> reduced,
        ChatMessage? existingSummaryMsg,
        Dictionary<ChatMessage, long> sequenceByMessage)
    {
        for (var i = reduced.Count - 1; i >= 0; i--)
        {
            var msg = reduced[i];
            if (ReferenceEquals(msg, existingSummaryMsg)) continue;
            if (sequenceByMessage.ContainsKey(msg)) continue;

            var isMarkedSummary = msg.AdditionalProperties?.TryGetValue(CompactionMessageGroup.SummaryPropertyKey, out var flag) == true
                && flag is true;
            if ((isMarkedSummary || msg.Role == ChatRole.Assistant) && !string.IsNullOrWhiteSpace(msg.Text))
            {
                return StripMafSummaryPrefix(msg.Text);
            }
        }

        return null;
    }

    private static string StripMafSummaryPrefix(string raw)
    {
        var trimmed = raw.Trim();
        const string prefix = "[Summary]";
        return trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[prefix.Length..].TrimStart('\r', '\n', ' ')
            : trimmed;
    }

    private static long ExtractCoveredThroughSequence(
        IReadOnlyList<ChatMessage> reduced,
        Dictionary<ChatMessage, long> sequenceByMessage)
    {
        var preserved = new HashSet<ChatMessage>(reduced, ReferenceEqualityComparer.Instance);
        long maxCovered = 0;
        foreach (var (msg, seq) in sequenceByMessage)
        {
            if (!preserved.Contains(msg) && seq > maxCovered)
            {
                maxCovered = seq;
            }
        }

        return maxCovered;
    }

    private readonly record struct AiConfigKey(string Endpoint, string ApiKey, string ModelId, long TimeoutTicks);
}
