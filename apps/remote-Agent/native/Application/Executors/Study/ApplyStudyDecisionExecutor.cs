using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Study 路线决策执行器：优先使用 Input 显式提案，否则从共享 Workflow Context 读取跨 RequestPort 提案。</summary>
public sealed class ApplyStudyDecisionExecutor(
    ILearningStateTransitionService transitions,
    CurriculumValidator validator)
    : IWorkflowExecutor<ApplyStudyDecisionInput, ApplyStudyDecisionOutput>
{
    public async ValueTask<ApplyStudyDecisionOutput> ExecuteAsync(
        ApplyStudyDecisionInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (!input.Decision.Approved)
        {
            var cancelNote = string.IsNullOrWhiteSpace(input.Decision.CustomInput)
                ? "已取消本次学习路线，你可以随时换一个主题重新开始。"
                : $"已取消本次学习路线（备注：{input.Decision.CustomInput.Trim()}）。";
            return new ApplyStudyDecisionOutput(false, null, cancelNote);
        }

        var proposal = input.ExplicitProposal
            ?? await context.GetStateAsync<StudyPlanProposalDto>(WorkflowStateKeys.StudyProposal, cancellationToken)
            ?? validator.ValidateOrFallback(null, string.Empty);

        var initialState = transitions.InitializeFromDecision(proposal, input.Decision);
        await context.SetStateAsync(WorkflowStateKeys.StudyState, initialState, cancellationToken);
        return new ApplyStudyDecisionOutput(true, initialState, null);
    }
}
