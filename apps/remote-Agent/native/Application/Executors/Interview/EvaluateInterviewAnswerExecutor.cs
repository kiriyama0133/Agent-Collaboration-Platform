using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Interview 作答与代码评审执行器。</summary>
public sealed class EvaluateInterviewAnswerExecutor(
    IAgentRunner agentRunner,
    ILlmStructuredOutputParser parser,
    InterviewValidator validator)
    : IWorkflowExecutor<EvaluateInterviewAnswerInput, EvaluateInterviewAnswerOutput>
{
    public const int MaxReviewRounds = 6;

    public async ValueTask<EvaluateInterviewAnswerOutput> ExecuteAsync(
        EvaluateInterviewAnswerInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var q = input.Question;
        var evalPrompt = $"""
            Current Question: Q{q.Index}/{input.TotalCount}
            Title: {q.Title}
            Type: {q.Type}
            Topic: {q.Topic}
            Knowledge-Base Source: {q.SourceRef ?? "None"}
            Coding File Path: {q.FilePath ?? "None"}
            Follow-up Already Used (followUpUsed): {(input.FollowUpUsed ? "true" : "false")}
            Candidate Latest Response: {(input.IsCodeSubmitShortcut ? $"Candidate submitted code; please read `{q.FilePath}` and review the implementation." : input.LatestUserPrompt)}
            """;

        var evalMessages = new List<ChatMessage>(input.CurrentQuestionMessages)
        {
            new(ChatRole.User, evalPrompt)
        };

        var rounds = Math.Min(MaxReviewRounds, Math.Max(1, input.MaxRounds));
        var rawEval = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafInterviewEvaluator", InterviewInstructions.Evaluator, evalMessages, input.AllTools, rounds),
            cancellationToken))
        {
            rawEval.Append(update.TextDelta);
        }

        var raw = rawEval.ToString();
        var evaluation = validator.ValidateEvaluation(
            parser.TryParseInterviewEvaluationDraft(raw),
            parser.SanitizePlainText(raw),
            input.FollowUpUsed);
        return new EvaluateInterviewAnswerOutput(evaluation);
    }
}
