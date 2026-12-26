using System.Text;
using System.Text.RegularExpressions;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Interview 出题执行器：通过 <see cref="IChatEventPublisher"/> 独立发布流式增量，Input 不含回调委托。</summary>
public sealed class PresentInterviewQuestionExecutor(
    IAgentRunner agentRunner,
    IChatEventPublisher eventPublisher)
    : IWorkflowExecutor<PresentInterviewQuestionInput, PresentInterviewQuestionOutput>
{
    public const int MaxPresentRounds = 6;
    private static readonly Regex FilePathRegex = new(@"interview/[A-Za-z0-9_\-./]+\.ts", RegexOptions.Compiled);

    public async ValueTask<PresentInterviewQuestionOutput> ExecuteAsync(
        PresentInterviewQuestionInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var state = input.InterviewState;
        var q = state.Questions[state.CurrentIndex];
        var isCoding = string.Equals(q.Type, "coding", StringComparison.OrdinalIgnoreCase);
        var targetFile = isCoding
            ? (string.IsNullOrWhiteSpace(q.FilePath) ? $"interview/q{q.Index:D2}-coding.ts" : q.FilePath!)
            : null;

        var instructions = isCoding
            ? InterviewInstructions.BuildCodingPresenter(q, state.Questions.Count, targetFile!, input.McpServerInstructions)
            : InterviewInstructions.BuildTheoryPresenter(q, state.Questions.Count, input.McpServerInstructions);

        Func<string, bool>? toolFilter = isCoding
            ? null
            : name => name.StartsWith("rag_", StringComparison.OrdinalIgnoreCase);

        var promptMessages = InterviewStateRepository.BuildPresentationContext(q, state.Questions.Count, state.UserPreference);
        var rounds = Math.Min(MaxPresentRounds, Math.Max(1, input.MaxRounds));
        var output = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafInterviewPresenter", instructions, promptMessages, rounds, toolFilter),
            cancellationToken))
        {
            var clean = ToolMarkupSanitizer.StripLeakedToolMarkupChunk(update.TextDelta);
            if (string.IsNullOrEmpty(clean)) continue;
            output.Append(clean);
            await eventPublisher.PublishAsync(ChatStreamEvents.MessageDelta(clean), cancellationToken);
        }

        var fullText = output.ToString();
        string? resolvedPath = null;
        if (isCoding && targetFile is not null)
        {
            var matched = FilePathRegex.Match(fullText);
            resolvedPath = matched.Success ? matched.Value : targetFile;
        }

        return new PresentInterviewQuestionOutput(fullText, resolvedPath);
    }
}
