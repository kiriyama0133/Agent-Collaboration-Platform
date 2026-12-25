using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

public static class ContextMetadataKeys
{
    public const string SyntheticImageFlag = "__synthetic_tool_image";
}

public sealed record TrimmedContext(List<ChatMessage> Messages, int DroppedMessages, int EstimatedTokens);

/// <summary>
/// Token 估算抽象：允许不同基础设施实现替换为启发式估算或真实 BPE Tokenizer。
/// </summary>
public interface ITokenEstimator
{
    int Estimate(IEnumerable<ChatMessage> messages);
    int Estimate(ChatMessage message);
    int EstimateText(string? text);
}

/// <summary>
/// 上下文窗口裁切抽象：不同 Agent / Workflow 可重载或注入各自的裁切实现。
/// </summary>
public interface IContextWindowTrimmer
{
    TrimmedContext Trim(IReadOnlyList<ChatMessage> messages, int? budgetTokens);
}
