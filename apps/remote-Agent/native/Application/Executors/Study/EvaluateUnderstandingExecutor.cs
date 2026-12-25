using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Study 理解度评估执行器。</summary>
public sealed class EvaluateUnderstandingExecutor(
    IAgentRunner agentRunner,
    ILlmStructuredOutputParser parser)
    : IWorkflowExecutor<EvaluateUnderstandingInput, EvaluateUnderstandingOutput>
{
    public async ValueTask<EvaluateUnderstandingOutput> ExecuteAsync(
        EvaluateUnderstandingInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var evalPrompt = new StringBuilder();
        evalPrompt.AppendLine($"Overall Learning Objective: {input.StudyState.LearningObjective}");
        if (input.CurrentUnit is not null)
        {
            evalPrompt.AppendLine($"Current Unit: [{input.CurrentUnit.Id}] {input.CurrentUnit.Concept}");
            evalPrompt.AppendLine($"Unit Objective: {input.CurrentUnit.Objective}");
        }
        if (!string.IsNullOrWhiteSpace(input.StudyState.LastQuestion))
        {
            evalPrompt.AppendLine($"Previous Question: {input.StudyState.LastQuestion}");
        }
        evalPrompt.AppendLine($"Learner's Latest Input: {input.LearnerInput}");

        var raw = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest(
                "MafStudyEvaluatorAgent",
                StudyInstructions.Evaluator,
                [new ChatMessage(ChatRole.User, evalPrompt.ToString())],
                [],
                1),
            cancellationToken))
        {
            raw.Append(update.TextDelta);
        }

        var parsed = parser.ParseEvaluation(raw.ToString());
        if (parsed.IsSuccess && parsed.Value is { } draft && !string.IsNullOrWhiteSpace(draft.Intent))
        {
            return new EvaluateUnderstandingOutput(new StudyEvaluationResult(
                draft.Intent.Trim(),
                string.IsNullOrWhiteSpace(draft.Mastery) ? "partial" : draft.Mastery.Trim(),
                draft.Strengths ?? string.Empty,
                draft.Gaps ?? string.Empty,
                string.IsNullOrWhiteSpace(draft.NextAction) ? "clarify" : draft.NextAction.Trim(),
                draft.BriefFeedback ?? string.Empty));
        }

        return new EvaluateUnderstandingOutput(
            new StudyEvaluationResult("answer", "partial", string.Empty, string.Empty, "clarify", string.Empty));
    }
}
