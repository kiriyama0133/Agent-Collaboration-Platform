using System.Text;
using Maf.Design.Application.Executors.Plan.Contracts;
using Maf.Design.Application.Instructions;
using Maf.Design.Application.Services;

namespace Maf.Design.Application.Executors;

/// <summary>无状态设计规划执行器：只读探查画布与规范，输出包含 Design System 底座 + 页面清单 + 审计步骤的规划提案。</summary>
public sealed class BuildDesignPlanExecutor(
    IDesignAgentRunner agentRunner,
    ILlmDesignPlanParser parser,
    DesignPlanValidator validator) : IWorkflowExecutor<BuildDesignPlanInput, PlanProposalDto>
{
    public const int MaxPlannerRounds = 12;

    public async ValueTask<PlanProposalDto> ExecuteAsync(
        BuildDesignPlanInput input,
        CancellationToken cancellationToken)
    {
        var rounds = Math.Min(MaxPlannerRounds, Math.Max(1, input.MaxRounds));
        var rawPlan = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new DesignAgentRunRequest("MafDesignPlannerAgent", DesignPlanInstructions.Planner, input.BaseMessages, input.ReadOnlyTools, rounds),
            cancellationToken))
        {
            rawPlan.Append(update.TextDelta);
        }

        var raw = rawPlan.ToString();
        return validator.ValidateOrFallback(parser.TryParsePlanDraft(raw), raw);
    }
}
