using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maf.Design.Application;

public delegate ChatClientAgent DesignAgentBuilder(
    string name,
    string? instructions,
    IReadOnlyList<IClientTool> tools,
    int maxRounds,
    IContextWindowTrimmer? contextTrimmerOverride = null);

public sealed record DesignAgentRunRequest(
    string AgentName,
    string? Instructions,
    IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<IClientTool> Tools,
    int MaxRounds,
    IContextWindowTrimmer? ContextTrimmerOverride = null);

public readonly record struct DesignAgentRunUpdate(string TextDelta);

public interface IDesignAgentRunner
{
    IAsyncEnumerable<DesignAgentRunUpdate> RunStreamingAsync(
        DesignAgentRunRequest request,
        CancellationToken cancellationToken);
}

public sealed record DesignWorkflowContext(
    PreparedDesignTurn Turn,
    List<ChatMessage> BaseMessages,
    IReadOnlyList<IClientTool> CanvasTools,
    DesignTurnState State,
    IDesignAgentRunner AgentRunner,
    IChatEventPublisher EventPublisher,
    Func<string, TaskCompletionSource<PlanDecisionDto>>? RegisterPlanWaiter);

public interface IDesignWorkflowStrategy
{
    string Mode { get; }
    IContextWindowTrimmer? ContextTrimmer => null;
    Task ExecuteAsync(DesignWorkflowContext context, CancellationToken cancellationToken);
}
