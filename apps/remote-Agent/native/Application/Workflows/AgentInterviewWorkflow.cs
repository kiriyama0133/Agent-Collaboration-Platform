using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Services;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

/// <summary>
/// Interview 模式工作流编排器：
/// 通过 <see cref="IMafExecutorAdapter"/> 连接无状态 Executor，跨 RequestPort 提案通过 <see cref="IWorkflowExecutionContext"/> 传递（零可变闭包变量）。
/// </summary>
public sealed class AgentInterviewWorkflow(
    IInterviewStateRepository stateRepository,
    IContextWindowTrimmer interviewContextTrimmer,
    ILlmStructuredOutputParser parser,
    InterviewValidator validator,
    IMafExecutorAdapter executorAdapter) : IAgentWorkflowStrategy
{
    public string Mode => "interview";
    public IContextWindowTrimmer? ContextTrimmer => interviewContextTrimmer;

    public async Task ExecuteAsync(AgentWorkflowContext context, CancellationToken cancellationToken)
    {
        var latestUserPrompt = context.BaseMessages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var existingState = await stateRepository.LoadAsync(context.Turn.ConversationId, cancellationToken);

        if (existingState is null
            || string.Equals(existingState.Phase, "setup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(existingState.Phase, "completed", StringComparison.OrdinalIgnoreCase))
        {
            await RunSetupGraphAsync(context, latestUserPrompt, existingState, cancellationToken);
            return;
        }

        await RunInterviewTurnAsync(context, existingState, latestUserPrompt, cancellationToken);
    }

    private async Task RunSetupGraphAsync(
        AgentWorkflowContext context,
        string latestUserPrompt,
        InterviewStateDto? previousState,
        CancellationToken cancellationToken)
    {
        var ragTools = context.Tools.Where(t => IsRagToolName(t.Definition.Name)).ToList();
        var ragAvailable = ragTools.Count > 0;
        var previousAskedTitles = InterviewStateRepository.CollectPreviousAskedTitles(previousState);
        var isolatedSetupMessages = InterviewStateRepository.BuildSetupContext(latestUserPrompt, previousAskedTitles);

        var setupExecutor = new BuildInterviewSetupExecutor(context.AgentRunner, parser, validator);
        var questionExecutor = new GenerateInterviewQuestionsExecutor(context.AgentRunner, parser, validator);

        var planNode = executorAdapter.Bind<string, BuildInterviewSetupInput, BuildInterviewSetupOutput, InterviewSetupProposalDto>(
            setupExecutor,
            "InterviewSetupPlanner",
            (_, _, _) => ValueTask.FromResult(new BuildInterviewSetupInput(isolatedSetupMessages, ragTools, ragAvailable, context.State.MaxRounds)),
            (output, _, _) =>
            {
                context.State.AddStep(new ChatTraceStep(
                    "thought",
                    $"已准备面试配置：{output.Proposal.Title}（建议 {output.Proposal.RecommendedCount} 题{(previousAskedTitles.Count > 0 ? $"，已自动屏蔽 {previousAskedTitles.Count} 道历史已考题" : string.Empty)}）",
                    null, null, null, 0, false));
                return ValueTask.FromResult(output.Proposal);
            });

        var setupPort = RequestPort.Create<InterviewSetupProposalDto, InterviewSetupDecisionDto>("InterviewSetupPort");

        var startNode = executorAdapter.Bind<InterviewSetupDecisionDto, GenerateInterviewQuestionsInput, GenerateInterviewQuestionsOutput, string>(
            questionExecutor,
            "InterviewStartPresenter",
            async (decision, execContext, ct) =>
            {
                if (!decision.Approved)
                {
                    var cancelNote = string.IsNullOrWhiteSpace(decision.CustomInput)
                        ? "已取消本次模拟面试，随时可以重新发起。"
                        : $"已取消本次模拟面试（备注：{decision.CustomInput.Trim()}）。";
                    await PublishDeltaAsync(context, cancelNote, ct);
                    throw new InterviewCancelledException(cancelNote);
                }

                var proposal = await execContext.GetStateAsync<InterviewSetupProposalDto>(WorkflowStateKeys.InterviewSetupProposal, ct)
                    ?? validator.BuildSetupProposal(null, ragAvailable);
                var count = InterviewStateRepository.NormalizeCount(decision.QuestionCount);
                var mixMode = InterviewStateRepository.NormalizeMixMode(decision.MixMode);
                var customInput = string.IsNullOrWhiteSpace(decision.CustomInput) ? null : decision.CustomInput.Trim();

                context.State.ResetForNextPhase();
                return new GenerateInterviewQuestionsInput(
                    proposal.Title,
                    count,
                    mixMode,
                    proposal.SuggestedTopics,
                    customInput,
                    previousAskedTitles,
                    ragTools,
                    context.State.MaxRounds);
            },
            async (output, execContext, ct) =>
            {
                var questions = output.Questions.ToList();
                questions[0] = questions[0] with { Status = "in_progress" };

                var initialState = new InterviewStateDto(
                    Title: output.Title,
                    Phase: "interviewing",
                    QuestionCount: questions.Count,
                    MixMode: output.MixMode,
                    TopicFocus: output.TopicFocus,
                    Questions: questions,
                    CurrentIndex: 0,
                    FollowUpUsed: false,
                    UserPreference: output.UserPreference,
                    PreviousAskedTitles: previousAskedTitles);

                await execContext.SetStateAsync(WorkflowStateKeys.InterviewState, initialState, ct);
                await SaveAndPublishStateAsync(context, initialState, ct);
                await PresentQuestionAsync(context, initialState, previousFeedback: null, execContext, ct);
                return context.State.GetAnswer();
            });

        var workflow = new WorkflowBuilder(planNode)
            .WithName("MafAgentInterviewSetupWorkflow")
            .AddEdge(planNode, setupPort)
            .AddEdge(setupPort, startNode)
            .WithOutputFrom(startNode)
            .Build();

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, "start_interview", cancellationToken: cancellationToken);
        await foreach (var evt in run.WatchStreamAsync(cancellationToken))
        {
            if (evt is RequestInfoEvent requestEvt)
            {
                var proposal = requestEvt.Request.TryGetDataAs<InterviewSetupProposalDto>(out var parsedProposal) && parsedProposal is not null
                    ? parsedProposal
                    : validator.BuildSetupProposal(null, ragAvailable);

                await context.EventPublisher.PublishAsync(ChatStreamEvents.InterviewSetupRequested(proposal), cancellationToken);

                InterviewSetupDecisionDto decision;
                if (context.Waiters.RegisterInterviewWaiter is { } registerWaiter)
                {
                    var waiter = registerWaiter(proposal.RequestId);
                    await using var reg = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
                    decision = await waiter.Task;
                }
                else
                {
                    decision = new InterviewSetupDecisionDto(true, proposal.RecommendedCount, proposal.RecommendedMixMode);
                }

                await context.EventPublisher.PublishAsync(ChatStreamEvents.InterviewSetupResolved(decision), cancellationToken);
                await run.SendResponseAsync(requestEvt.Request.CreateResponse(decision));
            }
            else if (evt is WorkflowErrorEvent errorEvt)
            {
                if (errorEvt.Exception is InterviewCancelledException)
                {
                    return;
                }
                throw errorEvt.Exception ?? new InvalidOperationException("Interview 工作流执行失败");
            }
        }
    }

    private async Task RunInterviewTurnAsync(
        AgentWorkflowContext context,
        InterviewStateDto interviewState,
        string latestUserPrompt,
        CancellationToken cancellationToken)
    {
        var execContext = executorAdapter.CreateStandaloneContext();
        var shortcut = InterviewStateRepository.TryParseShortcut(latestUserPrompt);
        var currentQ = interviewState.CurrentIndex >= 0 && interviewState.CurrentIndex < interviewState.Questions.Count
            ? interviewState.Questions[interviewState.CurrentIndex]
            : null;

        if (currentQ is null || shortcut is { Kind: "finish" })
        {
            var completed = InterviewStateRepository.MarkCompleted(interviewState);
            await PresentFinalReportAsync(context, completed, execContext, cancellationToken);
            return;
        }

        if (shortcut is { Kind: "skip" })
        {
            var nextState = InterviewStateRepository.CompleteCurrentAndAdvance(interviewState, "skipped");
            await SaveAndPublishStateAsync(context, nextState, cancellationToken);

            if (nextState.Phase == "completed")
            {
                await PresentFinalReportAsync(context, nextState, execContext, cancellationToken);
            }
            else
            {
                await PresentQuestionAsync(context, nextState, $"已跳过第 {currentQ.Index} 题「{currentQ.Title}」，继续下一题。", execContext, cancellationToken);
            }
            return;
        }

        var currentQuestionMessages = InterviewStateRepository.SliceCurrentQuestionContext(
            context.BaseMessages,
            interviewState.FollowUpUsed);

        if (shortcut is { Kind: "hint" })
        {
            var hintExecutor = new GiveInterviewHintExecutor(context.AgentRunner, context.EventPublisher);
            var hintOutput = await hintExecutor.ExecuteAsync(
                new GiveInterviewHintInput(
                    currentQ,
                    interviewState.Questions.Count,
                    currentQuestionMessages,
                    context.Tools,
                    context.State.MaxRounds,
                    context.McpServerInstructions),
                execContext,
                cancellationToken);
            context.State.AppendAnswer(hintOutput.HintText);
            return;
        }

        var evalExecutor = new EvaluateInterviewAnswerExecutor(context.AgentRunner, parser, validator);
        var evalOutput = await evalExecutor.ExecuteAsync(
            new EvaluateInterviewAnswerInput(
                currentQ,
                interviewState.Questions.Count,
                interviewState.FollowUpUsed,
                shortcut is { Kind: "submit_code" },
                latestUserPrompt,
                currentQuestionMessages,
                context.Tools,
                context.State.MaxRounds),
            execContext,
            cancellationToken);
        var eval = evalOutput.Evaluation;

        context.State.ResetForNextPhase();

        if (eval.NeedFollowUp && !interviewState.FollowUpUsed && !string.IsNullOrWhiteSpace(eval.FollowUpQuestion))
        {
            var followState = InterviewStateRepository.MarkFollowUpUsed(interviewState);
            await SaveAndPublishStateAsync(context, followState, cancellationToken);

            var followText = $"""
                **点评**：{eval.BriefFeedback}

                **追问（第 {currentQ.Index} 题）**：{eval.FollowUpQuestion}
                """;
            await PublishDeltaAsync(context, followText, cancellationToken);
            return;
        }

        var combinedFeedback = string.IsNullOrWhiteSpace(eval.Gaps)
            ? eval.BriefFeedback
            : $"{eval.BriefFeedback}（待补强：{eval.Gaps}）";

        var advanced = InterviewStateRepository.CompleteCurrentAndAdvance(
            interviewState, "answered", eval.Score, combinedFeedback);
        await SaveAndPublishStateAsync(context, advanced, cancellationToken);

        var feedbackSummary = $"""
            ### 第 {currentQ.Index} 题点评（得分：{eval.Score}/10）
            - **亮点**：{eval.Strengths}
            {(string.IsNullOrWhiteSpace(eval.Gaps) ? string.Empty : $"- **待改进**：{eval.Gaps}")}
            - **总结**：{eval.BriefFeedback}
            """;

        if (advanced.Phase == "completed")
        {
            await PublishDeltaAsync(context, feedbackSummary + "\n\n---\n\n", cancellationToken);
            await PresentFinalReportAsync(context, advanced, execContext, cancellationToken);
            return;
        }

        await PresentQuestionAsync(context, advanced, feedbackSummary, execContext, cancellationToken);
    }

    private async Task PresentQuestionAsync(
        AgentWorkflowContext context,
        InterviewStateDto interviewState,
        string? previousFeedback,
        IWorkflowExecutionContext execContext,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(previousFeedback))
        {
            await PublishDeltaAsync(context, previousFeedback.Trim() + "\n\n---\n\n", cancellationToken);
        }

        var presenter = new PresentInterviewQuestionExecutor(context.AgentRunner, context.EventPublisher);
        var result = await presenter.ExecuteAsync(
            new PresentInterviewQuestionInput(
                interviewState,
                context.Tools,
                context.State.MaxRounds,
                context.McpServerInstructions),
            execContext,
            cancellationToken);
        context.State.AppendAnswer(result.FullText);

        if (!string.IsNullOrWhiteSpace(result.ResolvedFilePath))
        {
            var updated = InterviewStateRepository.SetCurrentFilePath(interviewState, result.ResolvedFilePath);
            await SaveAndPublishStateAsync(context, updated, cancellationToken);
        }
    }

    private async Task PresentFinalReportAsync(
        AgentWorkflowContext context,
        InterviewStateDto completedState,
        IWorkflowExecutionContext execContext,
        CancellationToken cancellationToken)
    {
        await SaveAndPublishStateAsync(context, completedState, cancellationToken);
        var reporter = new PresentInterviewReportExecutor(context.AgentRunner, context.EventPublisher);
        var reportOutput = await reporter.ExecuteAsync(
            new PresentInterviewReportInput(completedState, context.McpServerInstructions),
            execContext,
            cancellationToken);
        context.State.AppendAnswer(reportOutput.Report);
    }

    private async Task SaveAndPublishStateAsync(
        AgentWorkflowContext context,
        InterviewStateDto state,
        CancellationToken ct)
    {
        await stateRepository.SaveAsync(context.Turn.ConversationId, state, ct);
        await context.EventPublisher.PublishAsync(ChatStreamEvents.InterviewStateUpdated(state), ct);
    }

    private static ValueTask PublishDeltaAsync(AgentWorkflowContext context, string delta, CancellationToken ct)
    {
        context.State.AppendAnswer(delta);
        return context.EventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(delta), ct);
    }

    private static bool IsRagToolName(string name) =>
        name.StartsWith("rag_", StringComparison.OrdinalIgnoreCase);

    private sealed class InterviewCancelledException(string message) : Exception(message);
}
