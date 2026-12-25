using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Services;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// Study 模式工作流编排器：
/// 通过 <see cref="IMafExecutorAdapter"/> 连接无状态 Executor，跨 RequestPort 提案通过 <see cref="IWorkflowExecutionContext"/> 传递（零可变闭包变量）。
/// </summary>
public sealed class AgentStudyWorkflow(
    IStudyStateRepository stateRepository,
    ILlmStructuredOutputParser parser,
    ILearningStateTransitionService transitions,
    CurriculumValidator validator,
    IMafExecutorAdapter executorAdapter) : IAgentWorkflowStrategy
{
    public string Mode => "study";

    public async Task ExecuteAsync(AgentWorkflowContext context, CancellationToken cancellationToken)
    {
        var studyTools = context.Tools.Where(t => IsStudyAllowedToolName(t.Definition.Name)).ToList();
        var latestUserPrompt = context.BaseMessages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var existingState = await stateRepository.LoadAsync(context.Turn.ConversationId, cancellationToken);

        if (existingState is null || string.Equals(existingState.Phase, "planning", StringComparison.OrdinalIgnoreCase))
        {
            await RunCurriculumGraphAsync(context, studyTools, cancellationToken);
            return;
        }

        if (string.Equals(existingState.Phase, "completed", StringComparison.OrdinalIgnoreCase))
        {
            var shortcut = StudyStateRepository.TryParseShortcut(latestUserPrompt);
            if (shortcut is { Kind: "jump", TargetUnitId: { } targetId })
            {
                var jumped = transitions.ApplyShortcut(existingState, new StudyShortcut("jump", targetId));
                await ExecuteTransitionAsync(context, studyTools, jumped, executorAdapter.CreateStandaloneContext(), cancellationToken);
                return;
            }

            await RunCurriculumGraphAsync(context, studyTools, cancellationToken);
            return;
        }

        await RunLearningTurnAsync(context, studyTools, existingState, latestUserPrompt, cancellationToken);
    }

    internal static bool IsStudyAllowedToolName(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower is "write_file" or "edit_file" or "delete_entry" or "create_dir" or "rename_entry" or "move_entry"
            or "run_command" or "run_ssh")
        {
            return false;
        }

        return !(lower.Contains("shell") || lower.Contains("exec_command") || lower.Contains("delete_file") || lower.Contains("write_"));
    }

    private async Task RunCurriculumGraphAsync(
        AgentWorkflowContext context,
        IReadOnlyList<IAgentTool> studyTools,
        CancellationToken cancellationToken)
    {
        var buildExecutor = new BuildCurriculumExecutor(context.AgentRunner, parser, validator);
        var decisionExecutor = new ApplyStudyDecisionExecutor(transitions, validator);

        var builderNode = executorAdapter.Bind<string, BuildCurriculumInput, BuildCurriculumOutput, StudyPlanProposalDto>(
            buildExecutor,
            "StudyCurriculumBuilder",
            (_, _, _) => ValueTask.FromResult(new BuildCurriculumInput(context.BaseMessages, studyTools, context.State.MaxRounds)),
            (output, _, _) =>
            {
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    $"已构建学习路线：{output.Proposal.LearningObjective}（共 {output.Proposal.Units.Count} 个单元）",
                    null, null, null, 0, false));
                return ValueTask.FromResult(output.Proposal);
            });

        var confirmPort = RequestPort.Create<StudyPlanProposalDto, StudyPlanDecisionDto>("StudyCurriculumPort");

        var applyDecisionNode = executorAdapter.Bind<StudyPlanDecisionDto, ApplyStudyDecisionInput, ApplyStudyDecisionOutput, ApplyStudyDecisionOutput>(
            decisionExecutor,
            "StudyDecisionApplier",
            (decision, _, _) => ValueTask.FromResult(new ApplyStudyDecisionInput(decision)),
            async (result, execContext, ct) =>
            {
                if (!result.Approved)
                {
                    var note = result.CancelMessage ?? "已取消本次学习路线。";
                    context.State.AppendAnswer(note);
                    await context.EventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(note), ct);
                    return result;
                }

                context.State.ResetForNextPhase();
                var initialState = result.InitialState!;
                var outcome = initialState.Phase == "completed"
                    ? LearningTransitionOutcome.Synthesize
                    : LearningTransitionOutcome.PresentUnit;
                await ExecuteTransitionAsync(
                    context,
                    studyTools,
                    new LearningTransitionResult(outcome, initialState, null),
                    execContext,
                    ct);
                return result;
            });

        var workflow = new WorkflowBuilder(builderNode)
            .WithName("MafAgentStudyCurriculumWorkflow")
            .AddEdge(builderNode, confirmPort)
            .AddEdge(confirmPort, applyDecisionNode)
            .WithOutputFrom(applyDecisionNode)
            .Build();

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, "start", cancellationToken: cancellationToken);
        await foreach (var wfEvent in run.WatchStreamAsync(cancellationToken))
        {
            if (wfEvent is RequestInfoEvent reqInfo
                && reqInfo.Request.TryGetDataAs<StudyPlanProposalDto>(out var proposal)
                && proposal is not null)
            {
                await context.EventPublisher.PublishAsync(ChatStreamEvents.StudyPlanRequested(proposal), cancellationToken);

                StudyPlanDecisionDto decision;
                if (context.Waiters.RegisterStudyWaiter is { } registerWaiter)
                {
                    var waiter = registerWaiter(proposal.RequestId);
                    await using var reg = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
                    decision = await waiter.Task;
                }
                else
                {
                    decision = new StudyPlanDecisionDto(Approved: true);
                }

                await context.EventPublisher.PublishAsync(ChatStreamEvents.StudyPlanResolved(decision), cancellationToken);
                await run.SendResponseAsync(reqInfo.Request.CreateResponse(decision));
            }
        }
    }

    private async Task RunLearningTurnAsync(
        AgentWorkflowContext context,
        IReadOnlyList<IAgentTool> studyTools,
        StudyStateDto currentState,
        string latestUserPrompt,
        CancellationToken cancellationToken)
    {
        var execContext = executorAdapter.CreateStandaloneContext();
        var shortcut = StudyStateRepository.TryParseShortcut(latestUserPrompt);
        if (shortcut is { } sc)
        {
            var transition = transitions.ApplyShortcut(currentState, sc);
            await ExecuteTransitionAsync(context, studyTools, transition, execContext, cancellationToken);
            return;
        }

        var currentUnit = currentState.Units.ElementAtOrDefault(currentState.CurrentUnitIndex);
        var evaluator = new EvaluateUnderstandingExecutor(context.AgentRunner, parser);
        var evalOutput = await evaluator.ExecuteAsync(
            new EvaluateUnderstandingInput(currentState, currentUnit, latestUserPrompt),
            execContext,
            cancellationToken);
        var eval = evalOutput.Evaluation;

        context.State.AddStep(new ChatTraceStep(
            "thought",
            $"理解度评估：{eval.Intent} / {eval.Mastery} → {eval.NextAction}",
            null, null, null, 0, false));

        var evalTransition = transitions.ApplyEvaluation(currentState, eval, latestUserPrompt);
        await ExecuteTransitionAsync(context, studyTools, evalTransition, execContext, cancellationToken);
    }

    private async Task ExecuteTransitionAsync(
        AgentWorkflowContext context,
        IReadOnlyList<IAgentTool> studyTools,
        LearningTransitionResult transition,
        IWorkflowExecutionContext execContext,
        CancellationToken cancellationToken)
    {
        if (transition.Outcome == LearningTransitionOutcome.RebuildCurriculum)
        {
            await RunCurriculumGraphAsync(context, studyTools, cancellationToken);
            return;
        }

        await stateRepository.SaveAsync(context.Turn.ConversationId, transition.NextState, cancellationToken);
        await context.EventPublisher.PublishAsync(ChatStreamEvents.StudyStateUpdated(transition.NextState), cancellationToken);

        if (transition.Outcome == LearningTransitionOutcome.Synthesize)
        {
            var synthesizer = new SynthesizeExecutor(context.AgentRunner, context.EventPublisher);
            var synth = await synthesizer.ExecuteAsync(
                new SynthesizeInput(
                    transition.NextState,
                    context.BaseMessages,
                    studyTools,
                    context.State.MaxRounds,
                    transition.Feedback,
                    context.McpServerInstructions),
                execContext,
                cancellationToken);
            context.State.AppendAnswer(synth.SynthesisText);
            return;
        }

        var presenter = new PresentUnitExecutor(context.AgentRunner, context.EventPublisher);
        var presented = await presenter.ExecuteAsync(
            new PresentUnitInput(
                transition.NextState,
                context.BaseMessages,
                studyTools,
                context.State.MaxRounds,
                transition.Feedback,
                context.McpServerInstructions),
            execContext,
            cancellationToken);
        context.State.AppendAnswer(presented.FullText);

        if (!string.IsNullOrWhiteSpace(presented.ExtractedQuestion))
        {
            var withQuestion = transition.NextState with { LastQuestion = presented.ExtractedQuestion };
            await stateRepository.SaveAsync(context.Turn.ConversationId, withQuestion, cancellationToken);
            await context.EventPublisher.PublishAsync(ChatStreamEvents.StudyStateUpdated(withQuestion), cancellationToken);
        }
    }
}
