using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

public sealed record AgentRunRequest(
    string AgentName,
    string? Instructions,
    IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<IAgentTool> Tools,
    int MaxRounds,
    IContextWindowTrimmer? ContextTrimmerOverride = null);

/// <summary>
/// 统一 Agent 流式输出抽象事件：
/// 工具调用、思维链与 Token 用量追踪由底层中间件自动记录并推送，上层业务节点仅消费流式文本增量。
/// </summary>
public readonly record struct AgentRunUpdate(string TextDelta);

/// <summary>
/// Agent 执行抽象：隔离 Application 层与具体 MAF <c>ChatClientAgent</c> SDK 调用，便于 Executor 独立单测。
/// </summary>
public interface IAgentRunner
{
    IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
        AgentRunRequest request,
        CancellationToken cancellationToken);
}
