namespace Maf.Agent.Application;

/// <summary>上下文摘要请求契约（纯应用模型，零 MAF/AI SDK 依赖）。</summary>
public sealed record SummarizationRequest(
    ConversationSummaryDto? ExistingSummary,
    IReadOnlyList<TurnMessage> UnsummarizedMessages,
    int MinimumPreservedGroups,
    ContextOptionsDto? ContextOptions,
    string? CustomPrompt = null);

/// <summary>上下文摘要结果契约。</summary>
public sealed record SummarizationOutcome(
    bool Summarized,
    string? SummaryContent,
    long CoveredThroughSequence,
    string? ModelId,
    int EstimatedSummaryTokens);

/// <summary>
/// 会话摘要生成器抽象：
/// 由基础设施层基于 MAF <c>SummarizationCompactionStrategy</c> 实现，
/// 将已有摘要与未摘要原始消息增量压缩为新的摘要文本并精确回报覆盖的最高原始序号。
/// </summary>
public interface IConversationSummarizer
{
    /// <summary>校验并解析本次请求将使用的摘要模型 ID（同时校验自定义模型配置有效性）。</summary>
    string ResolveSummaryModelId(ContextOptionsDto? contextOptions);

    /// <summary>估算一组消息 + 固定开销的总 Token 数量。</summary>
    int EstimateContextTokens(
        IReadOnlyList<TurnMessage> messages,
        int systemAndToolOverheadTokens = 0,
        int reservedOutputTokens = 0);

    Task<SummarizationOutcome> SummarizeAsync(
        SummarizationRequest request,
        CancellationToken cancellationToken);
}
