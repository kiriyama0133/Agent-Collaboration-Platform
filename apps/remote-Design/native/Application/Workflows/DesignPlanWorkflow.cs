using Maf.Design.Application.Executors;
using Maf.Design.Application.Executors.Plan.Contracts;
using Maf.Design.Application.Services;
using Maf.Design.Infrastructure.Workflows.Maf;
using Microsoft.Agents.AI.Workflows;

namespace Maf.Design.Application;

/// <summary>
/// OpenPencil Plan 模式工作流编排器（Stitch Design-System-First 四节点 MAF Graph）：
/// BuildDesignPlanExecutor (只读规划)
///   → RequestPort (用户审批)
///   → DesignFoundationExecutor (Stage 1: 色卡、排版与基础组件库)
///   → DesignPagesExecutor (Stage 2: 复用组件库绘制主页面与其他页面)
///   → DesignLayoutAuditExecutor (Stage 3: 布局审计与视觉一致性收尾)
/// </summary>
public sealed class DesignPlanWorkflow(
    ILlmDesignPlanParser parser,
    DesignPlanValidator validator) : IDesignWorkflowStrategy
{
    public string Mode => "plan";

    public async Task ExecuteAsync(DesignWorkflowContext context, CancellationToken cancellationToken)
    {
        var readOnlyTools = context.CanvasTools.Where(t => IsReadOnlyDesignTool(t.Definition.Name)).ToList();
        var buildExecutor = new BuildDesignPlanExecutor(context.AgentRunner, parser, validator);
        var foundationExecutor = new DesignFoundationExecutor(context.AgentRunner, validator, context.EventPublisher);
        var pagesExecutor = new DesignPagesExecutor(context.AgentRunner, validator, context.EventPublisher);
        var auditExecutor = new DesignLayoutAuditExecutor(context.AgentRunner, validator, context.EventPublisher);

        PlanProposalDto? currentProposal = null;

        var plannerNode = MafExecutorAdapter.Bind<string, BuildDesignPlanInput, PlanProposalDto>(
            buildExecutor,
            "DesignPlannerExecutor",
            _ => new BuildDesignPlanInput(context.BaseMessages, readOnlyTools, context.State.MaxRounds),
            onCompleted: (proposal, _) =>
            {
                currentProposal = proposal;
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    $"已生成 Stitch 分阶段设计规划：{proposal.Title}（共 {proposal.Steps.Count} 步）",
                    null, null, null, 0, false));
                return ValueTask.CompletedTask;
            });

        var approvalPort = RequestPort.Create<PlanProposalDto, PlanDecisionDto>("DesignPlanApprovalPort");

        var foundationNode = MafExecutorAdapter.Bind<PlanDecisionDto, DesignFoundationInput, DesignFoundationOutput>(
            foundationExecutor,
            "DesignFoundationExecutor",
            decision =>
            {
                if (decision.Approved)
                {
                    context.State.ResetForNextPhase();
                    context.State.AddStep(new ChatTraceStep(
                        "thought",
                        "阶段 1/3：开始绘制色卡、排版规范与基础组件库（Design System）…",
                        null, null, null, 0, false));
                }

                return new DesignFoundationInput(
                    Plan: currentProposal ?? validator.ValidateOrFallback(null, null),
                    Decision: decision,
                    BaseMessages: context.BaseMessages,
                    AllTools: context.CanvasTools,
                    MaxRounds: context.State.MaxRounds);
            },
            onCompleted: (output, _) =>
            {
                if (!string.IsNullOrEmpty(output.FoundationSummary))
                {
                    context.State.AppendAnswer(output.FoundationSummary);
                }
                return ValueTask.CompletedTask;
            });

        var pagesNode = MafExecutorAdapter.Bind<DesignFoundationOutput, DesignPagesInput, DesignPagesOutput>(
            pagesExecutor,
            "DesignPagesExecutor",
            foundation =>
            {
                context.State.ResetForNextPhase();
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    "阶段 2/3：基于已建立的色卡与基础组件库，开始绘制主页面与其他页面…",
                    null, null, null, 0, false));

                return new DesignPagesInput(
                    Plan: foundation.Plan,
                    Decision: foundation.Decision,
                    FoundationSummary: foundation.FoundationSummary,
                    BaseMessages: context.BaseMessages,
                    AllTools: context.CanvasTools,
                    MaxRounds: context.State.MaxRounds);
            },
            onCompleted: (output, _) =>
            {
                if (!string.IsNullOrEmpty(output.PagesSummary))
                {
                    context.State.AppendAnswer(output.PagesSummary);
                }
                return ValueTask.CompletedTask;
            });

        var auditNode = MafExecutorAdapter.Bind<DesignPagesOutput, DesignLayoutAuditInput, DesignLayoutAuditOutput>(
            auditExecutor,
            "DesignLayoutAuditExecutor",
            pages =>
            {
                context.State.ResetForNextPhase();
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    "阶段 3/3：开始对已绘制页面执行布局审计与视觉一致性收尾…",
                    null, null, null, 0, false));

                return new DesignLayoutAuditInput(
                    Plan: pages.Plan,
                    FoundationSummary: pages.FoundationSummary,
                    PagesSummary: pages.PagesSummary,
                    AllTools: context.CanvasTools,
                    MaxRounds: context.State.MaxRounds);
            },
            onCompleted: (output, _) =>
            {
                if (!string.IsNullOrEmpty(output.AuditSummary))
                {
                    context.State.AppendAnswer(output.AuditSummary);
                }
                return ValueTask.CompletedTask;
            });

        var workflow = new WorkflowBuilder(plannerNode)
            .WithName("MafDesignStitchPlanWorkflow")
            .AddEdge(plannerNode, approvalPort)
            .AddEdge(approvalPort, foundationNode)
            .AddEdge<DesignFoundationOutput>(
                foundationNode,
                pagesNode,
                condition: output => output is { Approved: true } && !context.State.AbortedWithError)
            .AddEdge<DesignPagesOutput>(
                pagesNode,
                auditNode,
                condition: output => output is not null && !context.State.AbortedWithError)
            .WithOutputFrom(foundationNode, auditNode)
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
                if (context.RegisterPlanWaiter is { } registerWaiter)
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

    internal static bool IsReadOnlyDesignTool(string name)
    {
        var lower = name.ToLowerInvariant();
        return !(lower.Contains("create") || lower.Contains("update") || lower.Contains("upsert")
            || lower.Contains("delete") || lower.Contains("remove") || lower.Contains("reparent")
            || lower.Contains("duplicate") || lower.Contains("arrange") || lower.Contains("instantiate")
            || lower.Contains("switch_page") || lower.Contains("add_page") || lower.Contains("rename")
            || lower.Contains("draw") || lower.Contains("batch") || lower.Contains("write"));
    }
}
