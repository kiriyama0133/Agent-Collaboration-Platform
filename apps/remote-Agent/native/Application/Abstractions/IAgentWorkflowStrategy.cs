namespace Maf.Agent.Application;

public sealed record AgentWorkflowWaiters(
    Func<string, TaskCompletionSource<PlanDecisionDto>>? RegisterPlanWaiter = null,
    Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? RegisterStudyWaiter = null,
    Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? RegisterInterviewWaiter = null);

/// <summary>
/// 纯应用层工作流执行上下文（零 MAF SDK、零 AI SDK、零 ChannelWriter 耦合）。
/// </summary>
public sealed record AgentWorkflowContext(
    PreparedAgentTurn Turn,
    List<TurnMessage> BaseMessages,
    string? McpServerInstructions,
    AgentTurnState State,
    IAgentRunner AgentRunner,
    IChatEventPublisher EventPublisher,
    AgentWorkflowWaiters Waiters,
    IReadOnlyList<string> AvailableToolNames);

/// <summary>
/// Agent 执行模式工作流策略抽象：
/// <see cref="AgentTurnRunner"/> 仅依赖该接口按 mode 分发，不再硬编码具体工作流分支；
/// 具体工作流可通过重载 <see cref="ContextTrimmer"/> 定义专属的上下文裁切策略。
/// </summary>
public interface IAgentWorkflowStrategy
{
    string Mode { get; }

    /// <summary>可选：覆盖默认的上下文裁切策略。返回 null 时使用运行器注入的默认裁切器。</summary>
    ITurnContextTrimmer? ContextTrimmer => null;

    Task ExecuteAsync(AgentWorkflowContext context, CancellationToken cancellationToken);
}
