using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>创建子 Agent 的委托：支持按子阶段或具体工作流重载独立的 <see cref="IContextWindowTrimmer"/>。</summary>
public delegate ChatClientAgent AgentBuilder(
    string name,
    string? instructions,
    IReadOnlyList<IAgentTool> tools,
    int maxRounds,
    IContextWindowTrimmer? contextTrimmerOverride = null);

public sealed record AgentWorkflowWaiters(
    Func<string, TaskCompletionSource<PlanDecisionDto>>? RegisterPlanWaiter = null,
    Func<string, TaskCompletionSource<StudyPlanDecisionDto>>? RegisterStudyWaiter = null,
    Func<string, TaskCompletionSource<InterviewSetupDecisionDto>>? RegisterInterviewWaiter = null);

public sealed record AgentWorkflowContext(
    PreparedAgentTurn Turn,
    List<ChatMessage> BaseMessages,
    IReadOnlyList<IAgentTool> Tools,
    string? McpServerInstructions,
    AgentTurnState State,
    IAgentRunner AgentRunner,
    IChatEventPublisher EventPublisher,
    AgentWorkflowWaiters Waiters);

/// <summary>
/// Agent 执行模式工作流策略抽象：
/// <see cref="AgentTurnRunner"/> 仅依赖该接口按 mode 分发，不再硬编码具体工作流分支；
/// 具体工作流可通过重载 <see cref="ContextTrimmer"/> 定义专属的上下文裁切策略。
/// </summary>
public interface IAgentWorkflowStrategy
{
    string Mode { get; }

    /// <summary>可选：覆盖默认的上下文裁切策略。返回 null 时使用运行器注入的默认裁切器。</summary>
    IContextWindowTrimmer? ContextTrimmer => null;

    Task ExecuteAsync(AgentWorkflowContext context, CancellationToken cancellationToken);
}
