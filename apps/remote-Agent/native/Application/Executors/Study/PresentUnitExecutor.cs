using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Instructions;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Study 单元讲解执行器：通过 <see cref="IChatEventPublisher"/> 独立发布流式增量，Input 不含回调委托。</summary>
public sealed class PresentUnitExecutor(
    IAgentRunner agentRunner,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<PresentUnitInput, PresentUnitOutput>
{
    public async ValueTask<PresentUnitOutput> ExecuteAsync(
        PresentUnitInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var currentUnit = input.StudyState.Units.ElementAtOrDefault(input.StudyState.CurrentUnitIndex);
        var instructions = StudyInstructions.BuildUnitPresenter(
            input.StudyState,
            currentUnit,
            input.EvaluationFeedback,
            input.McpServerInstructions);

        var output = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafStudyPresenterAgent", instructions, input.BaseMessages, input.MaxRounds, input.ToolFilter),
            cancellationToken))
        {
            output.Append(update.TextDelta);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(update.TextDelta), cancellationToken);
        }

        var fullText = output.ToString();
        return new PresentUnitOutput(fullText, ExtractLastQuestion(fullText));
    }

    internal static string? ExtractLastQuestion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].Contains('？') || lines[i].Contains('?'))
            {
                return lines[i].Length <= 300 ? lines[i] : lines[i][..300];
            }
        }
        return null;
    }
}
