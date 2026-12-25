using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors;
using Maf.Agent.Application.Executors.Plan.Contracts;
using Maf.Agent.Application.Executors.Shared;
using Maf.Agent.Application.Executors.Shared.Contracts;
using Maf.Agent.Application.Services;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// Plan 模式工作流编排器：
/// 通过 <see cref="IMafExecutorAdapter"/> 连接无状态 Executor，跨 RequestPort 提案通过 <see cref="IWorkflowExecutionContext"/> 传递（零可变闭包变量）。
/// </summary>
public sealed class AgentPlanWorkflow(
    ILlmStructuredOutputParser parser,
    PlanProposalValidator validator,
    IMafExecutorAdapter executorAdapter) : IAgentWorkflowStrategy
{
    public string Mode => "plan";

    public async Task ExecuteAsync(AgentWorkflowContext context, CancellationToken cancellationToken)
    {
        var readOnlyTools = context.Tools.Where(t => IsReadOnlyToolName(t.Definition.Name)).ToList();
        var buildExecutor = new BuildPlanExecutor(context.AgentRunner, parser, validator);
        var executeExecutor = new ExecutePlanExecutor(context.AgentRunner, validator, context.EventPublisher);
        var reviewExecutor = new ProjectReviewExecutor(context.AgentRunner, context.EventPublisher);

        var plannerNode = executorAdapter.Bind<string, BuildPlanInput, BuildPlanOutput, PlanProposalDto>(
            buildExecutor,
            "PlannerExecutor",
            (_, _, _) => ValueTask.FromResult(new BuildPlanInput(context.BaseMessages, readOnlyTools, context.State.MaxRounds)),
            (output, _, _) =>
            {
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    $"已生成执行计划：{output.Proposal.Title}（共 {output.Proposal.Steps.Count} 步）",
                    null, null, null, 0, false));
                return ValueTask.FromResult(output.Proposal);
            });

        var approvalPort = RequestPort.Create<PlanProposalDto, PlanDecisionDto>("PlanApprovalPort");

        var executorNode = executorAdapter.Bind<PlanDecisionDto, ExecutePlanInput, ExecutePlanOutput, ExecutePlanOutput>(
            executeExecutor,
            "PlanExecutor",
            (decision, _, _) =>
            {
                if (decision.Approved) context.State.ResetForNextPhase();
                return ValueTask.FromResult(new ExecutePlanInput(
                    Decision: decision,
                    BaseMessages: context.BaseMessages,
                    AllTools: context.Tools,
                    MaxRounds: context.State.MaxRounds,
                    McpServerInstructions: context.McpServerInstructions));
            },
            (output, _, _) =>
            {
                if (!string.IsNullOrEmpty(output.OutputText))
                {
                    context.State.AppendAnswer(output.OutputText);
                }
                return ValueTask.FromResult(output);
            });

        var reviewNode = executorAdapter.Bind<ExecutePlanOutput, ProjectReviewInput, ProjectReviewOutput, ProjectReviewOutput>(
            reviewExecutor,
            "ProjectReviewExecutor",
            (execOutput, _, _) =>
            {
                var changeSummary = CodeChangeInspector.Inspect(context.State.SnapshotSteps());
                context.State.ResetForNextPhase();
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    $"检测到代码写操作（{string.Join("、", changeSummary.WriteToolsUsed)}），启动结构与模式收尾审视…",
                    null, null, null, 0, false));

                var originalGoal = context.BaseMessages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
                return ValueTask.FromResult(new ProjectReviewInput(
                    OriginalGoal: originalGoal,
                    ExecutionSummary: execOutput.OutputText,
                    ModifiedFiles: changeSummary.ModifiedFiles,
                    Tools: context.Tools,
                    MaxRounds: context.State.MaxRounds,
                    McpServerInstructions: context.McpServerInstructions));
            },
            (output, _, _) =>
            {
                if (!string.IsNullOrEmpty(output.ReviewText))
                {
                    context.State.AppendAnswer(output.ReviewText);
                }
                return ValueTask.FromResult(output);
            });

        var workflow = new WorkflowBuilder(plannerNode)
            .WithName("MafAgentPlanWorkflow")
            .AddEdge(plannerNode, approvalPort)
            .AddEdge(approvalPort, executorNode)
            .AddEdge<ExecutePlanOutput>(
                executorNode,
                reviewNode,
                condition: output => output is { Approved: true }
                    && !context.State.AbortedWithError
                    && CodeChangeInspector.Inspect(context.State.SnapshotSteps()).HasCodeChanges)
            .WithOutputFrom(executorNode, reviewNode)
            .Build();

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, "start", cancellationToken: cancellationToken);
        await foreach (var wfEvent in run.WatchStreamAsync(cancellationToken))
        {
            if (wfEvent is RequestInfoEvent reqInfo
                && reqInfo.Request.TryGetDataAs<PlanProposalDto>(out var proposal)
                && proposal is not null)
            {
                await context.EventPublisher.PublishAsync(ChatStreamEvents.PlanApprovalRequested(proposal), cancellationToken);

                PlanDecisionDto decision;
                if (context.Waiters.RegisterPlanWaiter is { } registerWaiter)
                {
                    var waiter = registerWaiter(proposal.RequestId);
                    await using var reg = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
                    decision = await waiter.Task;
                }
                else
                {
                    var rec = proposal.Options.FirstOrDefault(o => o.Recommended) ?? proposal.Options.FirstOrDefault();
                    decision = new PlanDecisionDto(true, rec?.Id, rec?.Label, null);
                }

                await context.EventPublisher.PublishAsync(ChatStreamEvents.PlanApprovalResolved(decision), cancellationToken);
                await run.SendResponseAsync(reqInfo.Request.CreateResponse(decision));
            }
        }
    }

    internal static bool IsReadOnlyToolName(string name)
    {
        var lower = name.ToLowerInvariant();
        return !(lower.Contains("write") || lower.Contains("edit") || lower.Contains("create")
            || lower.Contains("delete") || lower.Contains("remove") || lower.Contains("rename")
            || lower.Contains("move") || lower.Contains("update") || lower.Contains("patch")
            || lower.Contains("command") || lower.Contains("shell") || lower.Contains("exec")
            || lower.Contains("add_page") || lower.Contains("batch"));
    }
}
