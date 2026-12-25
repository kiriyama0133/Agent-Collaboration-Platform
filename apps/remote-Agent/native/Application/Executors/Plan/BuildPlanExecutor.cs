using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Plan.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Plan 规划阶段执行器：将提案写入共享 Workflow Context 供跨 RequestPort 节点读取。</summary>
public sealed class BuildPlanExecutor(
    IAgentRunner agentRunner,
    ILlmStructuredOutputParser parser,
    PlanProposalValidator validator)
    : IWorkflowExecutor<BuildPlanInput, BuildPlanOutput>
{
    public const int MaxPlannerRounds = 15;

    public async ValueTask<BuildPlanOutput> ExecuteAsync(
        BuildPlanInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var rounds = Math.Min(MaxPlannerRounds, Math.Max(1, input.MaxRounds));
        var rawPlan = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafPlannerAgent", PlanInstructions.Planner, input.BaseMessages, input.ReadOnlyTools, rounds),
            cancellationToken))
        {
            rawPlan.Append(update.TextDelta);
        }

        var raw = rawPlan.ToString();
        var proposal = validator.ValidateOrFallback(parser.TryParsePlanDraft(raw), parser.SanitizePlainText(raw));
        await context.SetStateAsync(WorkflowStateKeys.PlanProposal, proposal, cancellationToken);
        return new BuildPlanOutput(proposal);
    }
}
