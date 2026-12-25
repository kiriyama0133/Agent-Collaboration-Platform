using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Plan.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Plan 执行阶段执行器：通过 <see cref="IChatEventPublisher"/> 独立发布流式增量，通过 Workflow Context 读取跨 RequestPort 提案。</summary>
public sealed class ExecutePlanExecutor(
    IAgentRunner agentRunner,
    PlanProposalValidator validator,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<ExecutePlanInput, ExecutePlanOutput>
{
    public async ValueTask<ExecutePlanOutput> ExecuteAsync(
        ExecutePlanInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (!input.Decision.Approved)
        {
            var cancelNote = string.IsNullOrWhiteSpace(input.Decision.CustomInput)
                ? "已根据你的决定取消本次计划执行，未对工作区进行任何修改。"
                : $"已取消本次计划执行（备注：{input.Decision.CustomInput.Trim()}），未对工作区进行任何修改。";
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(cancelNote), cancellationToken);
            return new ExecutePlanOutput(false, cancelNote);
        }

        var plan = input.ExplicitPlan
            ?? await context.GetStateAsync<PlanProposalDto>(WorkflowStateKeys.PlanProposal, cancellationToken)
            ?? validator.ValidateOrFallback(null, string.Empty);

        var approvalPrompt = validator.BuildApprovedExecutionPrompt(plan, input.Decision);
        var execMessages = new List<ChatMessage>(input.BaseMessages)
        {
            new(ChatRole.User, approvalPrompt)
        };

        var instructions = PlanInstructions.BuildExecutor(input.McpServerInstructions);
        var output = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafExecutorAgent", instructions, execMessages, input.AllTools, input.MaxRounds),
            cancellationToken))
        {
            output.Append(update.TextDelta);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }

        return new ExecutePlanOutput(true, output.ToString());
    }
}
