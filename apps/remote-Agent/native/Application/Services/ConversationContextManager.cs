using System.Collections.Concurrent;
using Maf.Agent.Domain;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Application.Services;

/// <summary>单回合上下文装配与压缩后的结果。</summary>
public sealed record PreparedContextResult(
    List<TurnMessage> Messages,
    int EstimatedTokens,
    int? EffectiveBudgetTokens,
    int DroppedMessages,
    bool Summarized,
    ConversationSummaryDto? ActiveSummary);

/// <summary>
/// 无状态会话上下文压缩与装配协调器（Application 层，零 MAF / AI SDK 依赖）：
/// 1. 读取会话持久摘要与尚未被摘要覆盖的原始消息；
/// 2. 综合系统指令、工具定义、输出预留与消息正文估算完整 Token 开销；
/// 3. 超过压缩阈值时，按 SessionId 粒度串行化调用 <see cref="IConversationSummarizer"/> 生成增量摘要并原子落库；
/// 4. 重建上下文、重新估算 Token，若仍超预算则降级至既有 <see cref="ITurnContextTrimmer"/>。
/// </summary>
public sealed class ConversationContextManager(
    ISessionStore store,
    IConversationSummaryRepository summaryRepository,
    IConversationSummarizer summarizer,
    ILogger<ConversationContextManager> logger,
    Func<string, IReadOnlyList<ChatAttachment>>? extractAttachments = null)
{
    public const int MaxAllowedContextTokens = 2_000_000;
    public const int DefaultReservedOutputTokens = 4_096;
    public const int DefaultMinimumPreservedGroups = 4;
    public const double DefaultCompressionRatio = 0.75;
    private const int MaxHistoricalImageTurns = 3;

    // 仅保存按 SessionId 隔离的轻量异步信号量，绝不缓存任何单回合可变业务状态
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _sessionGates = new();

    public async Task<PreparedContextResult> PrepareContextAsync(
        PreparedAgentTurn turn,
        ProviderAdapter adapter,
        ITurnContextTrimmer fallbackTrimmer,
        ContextOptionsDto? rawOptions,
        int? legacyMaxContextTokens,
        int systemAndToolOverheadTokens,
        CancellationToken cancellationToken)
    {
        var options = NormalizeOptions(rawOptions, legacyMaxContextTokens);

        // 若启用了摘要且显式指定了自定义摘要模型，预先校验模型配置有效性（拒绝非法配置）
        if (options.EnableSummarization)
        {
            summarizer.ResolveSummaryModelId(options);
        }

        var (totalBudget, effectiveHistoryBudget, compressionThreshold, reservedOutput) =
            ResolveBudgets(adapter, options, systemAndToolOverheadTokens);

        var currentUserMessage = ExtractCurrentUserMessage(turn.Messages);
        var existingSummary = await summaryRepository.LoadAsync(turn.ConversationId, cancellationToken);
        var unsummarizedHistorical = await LoadUnsummarizedHistoricalAsync(
            turn,
            existingSummary?.ThroughSequence ?? 0,
            cancellationToken);

        var candidate = AssembleCandidate(existingSummary, unsummarizedHistorical, currentUserMessage);
        var estimatedTotal = summarizer.EstimateContextTokens(candidate, systemAndToolOverheadTokens, reservedOutput);
        var summarized = false;

        if (options.EnableSummarization
            && compressionThreshold is > 0
            && estimatedTotal > compressionThreshold.Value
            && unsummarizedHistorical.Count >= 2)
        {
            var gate = _sessionGates.GetOrAdd(turn.ConversationId, static _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                // 进入会话级互斥区后重新加载最新摘要，防止并发回合基于旧版本重复压缩
                existingSummary = await summaryRepository.LoadAsync(turn.ConversationId, cancellationToken);
                unsummarizedHistorical = await LoadUnsummarizedHistoricalAsync(
                    turn,
                    existingSummary?.ThroughSequence ?? 0,
                    cancellationToken);
                candidate = AssembleCandidate(existingSummary, unsummarizedHistorical, currentUserMessage);
                estimatedTotal = summarizer.EstimateContextTokens(candidate, systemAndToolOverheadTokens, reservedOutput);

                if (estimatedTotal > compressionThreshold.Value && unsummarizedHistorical.Count >= 2)
                {
                    var persisted = await TrySummarizeAndPersistAsync(
                        turn.ConversationId,
                        existingSummary,
                        unsummarizedHistorical,
                        options,
                        cancellationToken);

                    if (persisted is not null)
                    {
                        existingSummary = persisted;
                        summarized = true;
                        unsummarizedHistorical = await LoadUnsummarizedHistoricalAsync(
                            turn,
                            existingSummary.ThroughSequence,
                            cancellationToken);
                        candidate = AssembleCandidate(existingSummary, unsummarizedHistorical, currentUserMessage);
                        estimatedTotal = summarizer.EstimateContextTokens(candidate, systemAndToolOverheadTokens, reservedOutput);
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }

        // 重新估算后若仍超过有效历史预算（或摘要失败/未启用），交由既有 ContextWindowTrimmer 兜底裁剪
        var trimmed = fallbackTrimmer.Trim(candidate, effectiveHistoryBudget);
        var finalEstimated = trimmed.DroppedMessages > 0
            ? summarizer.EstimateContextTokens(trimmed.Messages, systemAndToolOverheadTokens, reservedOutput)
            : estimatedTotal;

        return new PreparedContextResult(
            Messages: trimmed.Messages,
            EstimatedTokens: finalEstimated,
            EffectiveBudgetTokens: totalBudget,
            DroppedMessages: trimmed.DroppedMessages,
            Summarized: summarized,
            ActiveSummary: existingSummary);
    }

    private async Task<ConversationSummaryDto?> TrySummarizeAndPersistAsync(
        Guid sessionId,
        ConversationSummaryDto? existingSummary,
        IReadOnlyList<TurnMessage> unsummarizedHistorical,
        ContextOptionsDto options,
        CancellationToken cancellationToken)
    {
        var previousThrough = existingSummary?.ThroughSequence ?? 0;
        var preservedGroups = Math.Min(DefaultMinimumPreservedGroups, Math.Max(1, unsummarizedHistorical.Count / 2));

        SummarizationOutcome outcome;
        try
        {
            outcome = await summarizer.SummarizeAsync(
                new SummarizationRequest(
                    ExistingSummary: existingSummary,
                    UnsummarizedMessages: unsummarizedHistorical,
                    MinimumPreservedGroups: preservedGroups,
                    ContextOptions: options),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Conversation summarization failed for session {SessionId}; falling back to context trimmer.", sessionId);
            return null;
        }

        if (!outcome.Summarized
            || string.IsNullOrWhiteSpace(outcome.SummaryContent)
            || outcome.CoveredThroughSequence <= previousThrough)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var nextVersion = (existingSummary?.Version ?? 0) + 1;
        var nextDto = new ConversationSummaryDto(
            Id: existingSummary?.Id ?? Guid.NewGuid(),
            SessionId: sessionId,
            Content: outcome.SummaryContent.Trim(),
            ThroughSequence: outcome.CoveredThroughSequence,
            Version: nextVersion,
            ModelId: outcome.ModelId,
            EstimatedTokens: outcome.EstimatedSummaryTokens,
            CreatedAt: existingSummary?.CreatedAt ?? now,
            UpdatedAt: now);

        try
        {
            return await summaryRepository.SaveAsync(nextDto, existingSummary?.Version ?? 0, cancellationToken);
        }
        catch (ConcurrencyConflictException ex)
        {
            logger.LogWarning(ex, "Optimistic concurrency conflict while saving summary for session {SessionId}; reloading latest.", sessionId);
            return await summaryRepository.LoadAsync(sessionId, cancellationToken);
        }
    }

    private async Task<List<TurnMessage>> LoadUnsummarizedHistoricalAsync(
        PreparedAgentTurn turn,
        long throughSequence,
        CancellationToken cancellationToken)
    {
        var persistedItems = await store.GetMessagesAfterSequenceAsync(turn.ConversationId, throughSequence, cancellationToken);
        if (persistedItems.Count > 0)
        {
            return BuildHistoricalMessages(persistedItems);
        }

        // 兼容未落库历史（如部分单元测试通过 `prepared with { Messages = [...] }` 注入内存历史）
        if (turn.Messages.Count <= 1)
        {
            return [];
        }

        var historical = new List<TurnMessage>(turn.Messages.Count - 1);
        for (var i = 0; i < turn.Messages.Count - 1; i++)
        {
            var msg = turn.Messages[i];
            if (msg.IsSummary) continue;
            if (msg.Sequence is { } seq && seq <= throughSequence) continue;
            historical.Add(msg);
        }

        return historical;
    }

    private List<TurnMessage> BuildHistoricalMessages(IReadOnlyList<SessionItemReadModel> items)
    {
        var parsed = items
            .Select(item => (
                item.Sequence,
                item.Role,
                Text: SessionContent.ExtractText(item.ContentJson),
                Attachments: extractAttachments?.Invoke(item.ContentJson) ?? []))
            .ToList();

        var remainingImageTurns = MaxHistoricalImageTurns;
        var result = new List<TurnMessage>(parsed.Count);
        for (var i = parsed.Count - 1; i >= 0; i--)
        {
            var entry = parsed[i];
            IReadOnlyList<ChatAttachment>? keptAttachments = null;
            if (entry.Attachments.Count > 0 && remainingImageTurns > 0)
            {
                keptAttachments = entry.Attachments;
                remainingImageTurns--;
            }

            var fallbackText = string.IsNullOrWhiteSpace(entry.Text) && keptAttachments is null && entry.Attachments.Count > 0
                ? $"[历史附图：{string.Join(", ", entry.Attachments.Select(a => a.Name))}]"
                : entry.Text;

            result.Add(new TurnMessage(entry.Role, fallbackText, keptAttachments, Sequence: entry.Sequence));
        }

        result.Reverse();
        return result;
    }

    private static TurnMessage? ExtractCurrentUserMessage(IReadOnlyList<TurnMessage> messages)
    {
        if (messages.Count == 0) return null;
        var last = messages[^1];
        return last.Sequence is null ? last : null;
    }

    private static List<TurnMessage> AssembleCandidate(
        ConversationSummaryDto? summary,
        IReadOnlyList<TurnMessage> unsummarizedHistorical,
        TurnMessage? currentUserMessage)
    {
        var list = new List<TurnMessage>(
            (summary is not null ? 1 : 0)
            + unsummarizedHistorical.Count
            + (currentUserMessage is not null ? 1 : 0));

        if (summary is not null && !string.IsNullOrWhiteSpace(summary.Content))
        {
            list.Add(new TurnMessage("assistant", summary.Content, IsSummary: true));
        }

        list.AddRange(unsummarizedHistorical);

        if (currentUserMessage is not null)
        {
            list.Add(currentUserMessage);
        }

        return list;
    }

    internal static ContextOptionsDto NormalizeOptions(ContextOptionsDto? raw, int? legacyMaxContextTokens)
    {
        if (raw is null)
        {
            return new ContextOptionsDto(
                EnableSummarization: true,
                MaxContextTokens: legacyMaxContextTokens is > 0 ? legacyMaxContextTokens : null);
        }

        if (raw.MaxContextTokens is < 0)
        {
            throw new InputValidationException("最大上下文预算不能为负数");
        }
        if (raw.CompressionThresholdTokens is < 0)
        {
            throw new InputValidationException("压缩触发阈值不能为负数");
        }

        var mergedMax = raw.MaxContextTokens is > 0
            ? raw.MaxContextTokens
            : (legacyMaxContextTokens is > 0 ? legacyMaxContextTokens : null);

        return raw with
        {
            SummaryModelMode = string.IsNullOrWhiteSpace(raw.SummaryModelMode)
                ? null
                : SummaryModelModes.Normalize(raw.SummaryModelMode),
            MaxContextTokens = mergedMax,
            CompressionThresholdTokens = raw.CompressionThresholdTokens is > 0 ? raw.CompressionThresholdTokens : null
        };
    }

    internal static (int? TotalBudget, int? EffectiveHistoryBudget, int? CompressionThreshold, int ReservedOutput) ResolveBudgets(
        ProviderAdapter adapter,
        ContextOptionsDto options,
        int systemAndToolOverheadTokens)
    {
        int? backendCap = adapter.InputTokenBudget is > 0 ? adapter.InputTokenBudget.Value : null;
        int? requested = options.MaxContextTokens is > 0
            ? Math.Min(options.MaxContextTokens.Value, MaxAllowedContextTokens)
            : null;

        // 前端预算不得超过后端模型约束
        int? totalBudget = (requested, backendCap) switch
        {
            (int req, int cap) => Math.Min(req, cap),
            (int req, null) => req,
            (null, int cap) => cap,
            _ => null
        };

        var rawReservedOutput = adapter.MaxOutputTokens is > 0 ? adapter.MaxOutputTokens.Value : DefaultReservedOutputTokens;
        var reservedOutput = totalBudget is > 0
            ? Math.Min(rawReservedOutput, Math.Max(64, totalBudget.Value / 4))
            : 0;

        var totalOverhead = Math.Max(0, systemAndToolOverheadTokens) + reservedOutput;
        int? effectiveHistoryBudget = totalBudget is > 0
            ? Math.Max(128, totalBudget.Value - totalOverhead)
            : null;

        int? compressionThreshold = null;
        if (options.EnableSummarization)
        {
            if (options.CompressionThresholdTokens is > 0)
            {
                var clamped = Math.Min(options.CompressionThresholdTokens.Value, MaxAllowedContextTokens);
                compressionThreshold = totalBudget is > 0
                    ? Math.Min(clamped, totalBudget.Value)
                    : clamped;
            }
            else if (totalBudget is > 0)
            {
                compressionThreshold = Math.Max(128, (int)Math.Floor(totalBudget.Value * DefaultCompressionRatio));
            }
        }

        return (totalBudget, effectiveHistoryBudget, compressionThreshold, reservedOutput);
    }
}
