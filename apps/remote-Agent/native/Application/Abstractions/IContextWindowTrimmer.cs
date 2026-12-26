namespace Maf.Agent.Application;

public static class ContextMetadataKeys
{
    public const string SyntheticImageFlag = "__synthetic_tool_image";
}

public sealed record TrimmedTurnContext(List<TurnMessage> Messages, int DroppedMessages, int EstimatedTokens);

/// <summary>
/// 应用层上下文窗口裁切抽象（基于纯应用层 <see cref="TurnMessage"/>，零 AI SDK 依赖）：
/// 不同 Workflow 策略可重载或注入各自的裁切实现（如滑动分组裁切、面试跨轮零污染隔离）。
/// </summary>
public interface ITurnContextTrimmer
{
    TrimmedTurnContext Trim(IReadOnlyList<TurnMessage> messages, int? budgetTokens);
}
