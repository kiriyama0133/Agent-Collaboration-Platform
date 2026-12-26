namespace Maf.Agent.Application;

/// <summary>
/// 纯应用层 Agent 执行请求：零 MAF / AI SDK 类型耦合。
/// 工具隔离通过 <see cref="ToolFilter"/> 名称谓词表达，由基础设施层解析并绑定底层工具实现。
/// </summary>
public sealed record AgentRunRequest(
    string AgentName,
    string? Instructions,
    IReadOnlyList<TurnMessage> Messages,
    int MaxRounds,
    Func<string, bool>? ToolFilter = null,
    int? TrailingMessageCap = null);

/// <summary>
/// 统一 Agent 流式输出抽象事件：
/// 工具调用、思维链与 Token 用量追踪由底层中间件自动记录并推送，上层业务节点仅消费流式文本增量。
/// </summary>
public readonly record struct AgentRunUpdate(string TextDelta);

/// <summary>
/// Agent 执行抽象：彻底隔离 Application 层与底层 AI SDK / MAF 运行时，便于 Executor 独立单测。
/// </summary>
public interface IAgentRunner
{
    IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
        AgentRunRequest request,
        CancellationToken cancellationToken);
}
