using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Study.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Study 课程大纲构建执行器：将提案写入共享 Workflow Context 供跨 RequestPort 节点读取。</summary>
public sealed class BuildCurriculumExecutor(
    IAgentRunner agentRunner,
    ILlmStructuredOutputParser parser,
    CurriculumValidator validator)
    : IWorkflowExecutor<BuildCurriculumInput, BuildCurriculumOutput>
{
    public const int MaxCurriculumRounds = 6;

    public async ValueTask<BuildCurriculumOutput> ExecuteAsync(
        BuildCurriculumInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var rounds = Math.Min(MaxCurriculumRounds, Math.Max(1, input.MaxRounds));
        var rawJson = new StringBuilder();

        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafStudyCurriculumAgent", StudyInstructions.CurriculumBuilder, input.BaseMessages, input.StudyTools, rounds),
            cancellationToken))
        {
            rawJson.Append(update.TextDelta);
        }

        var firstParse = parser.ParseCurriculum(rawJson.ToString());
        var validated = firstParse.IsSuccess ? validator.TryValidate(firstParse.Value) : null;
        if (validated is not null)
        {
            await context.SetStateAsync(WorkflowStateKeys.StudyProposal, validated, cancellationToken);
            return new BuildCurriculumOutput(validated);
        }

        var synthMessages = new List<ChatMessage>(input.BaseMessages);
        var cleanedDraft = parser.SanitizePlainText(rawJson.ToString());
        if (!string.IsNullOrEmpty(cleanedDraft))
        {
            synthMessages.Add(new ChatMessage(ChatRole.Assistant, cleanedDraft));
        }
        synthMessages.Add(new ChatMessage(
            ChatRole.User,
            "Stop calling tools and output ONLY the valid JSON learning curriculum object matching the schema above."));

        var synthRaw = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafStudyCurriculumSynthesizer", StudyInstructions.CurriculumBuilder, synthMessages, [], 1),
            cancellationToken))
        {
            synthRaw.Append(update.TextDelta);
        }

        var finalRaw = synthRaw.Length > 0 ? synthRaw.ToString() : rawJson.ToString();
        var secondParse = parser.ParseCurriculum(finalRaw);
        var proposal = validator.ValidateOrFallback(
            secondParse.IsSuccess ? secondParse.Value : null,
            parser.SanitizePlainText(finalRaw));

        await context.SetStateAsync(WorkflowStateKeys.StudyProposal, proposal, cancellationToken);
        return new BuildCurriculumOutput(proposal);
    }
}
