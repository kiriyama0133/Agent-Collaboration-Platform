namespace MafService.Domain.Conversations;

/// <summary>
/// 一轮模型请求的真实用量。InputTokens 里已经含 CachedInputTokens，OutputTokens 里已经含
/// ReasoningTokens —— 两者都是子集，聚合时不能再相加，否则账单对不上.
/// </summary>
public sealed record TokenUsage(int InputTokens, int OutputTokens, int CachedInputTokens, int ReasoningTokens)
{
    public static readonly TokenUsage Zero = new(0, 0, 0, 0);

    public bool IsEmpty => InputTokens == 0 && OutputTokens == 0 && CachedInputTokens == 0 && ReasoningTokens == 0;

    public TokenUsage Add(TokenUsage other) => new(
        InputTokens + other.InputTokens,
        OutputTokens + other.OutputTokens,
        CachedInputTokens + other.CachedInputTokens,
        ReasoningTokens + other.ReasoningTokens);
}
