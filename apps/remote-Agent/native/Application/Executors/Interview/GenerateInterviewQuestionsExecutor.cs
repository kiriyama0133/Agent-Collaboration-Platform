using System.Text;
using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Executors.Interview.Contracts;
using Maf.Agent.Application.Instructions;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors;

/// <summary>无状态 Interview 题单生成执行器（无硬编码保底题池，严格执行跨轮去重）。</summary>
public sealed class GenerateInterviewQuestionsExecutor(
    IAgentRunner agentRunner,
    ILlmStructuredOutputParser parser,
    InterviewValidator validator)
    : IWorkflowExecutor<GenerateInterviewQuestionsInput, GenerateInterviewQuestionsOutput>
{
    public const int MaxQuestionGenRounds = 6;

    public async ValueTask<GenerateInterviewQuestionsOutput> ExecuteAsync(
        GenerateInterviewQuestionsInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken)
    {
        var exclusionSection = input.PreviousAskedTitles.Count > 0
            ? $"\n- Previously asked questions to exclude (NEVER repeat):\n{string.Join("\n", input.PreviousAskedTitles.Select((t, i) => $"  {i + 1}. {t}"))}"
            : string.Empty;

        var genMessages = new List<ChatMessage>
        {
            new(ChatRole.User, $"""
                Generate a brand-new mock interview question list (do not be biased by prior rounds):
                - Title: {input.Title}
                - Question Count: {input.QuestionCount} (strictly {input.QuestionCount})
                - Mix Mode: {input.MixMode} (mixed=theory + coding .ts, coding=all coding .ts, theory=all theory)
                - Suggested Topics: {string.Join(", ", input.SuggestedTopics)}
                - Candidate Focus / Preference: {input.CustomInput ?? "None"}{exclusionSection}
                """)
        };

        var rounds = Math.Min(MaxQuestionGenRounds, Math.Max(1, input.MaxRounds));
        var rawQuestions = new StringBuilder();
        await foreach (var update in agentRunner.RunStreamingAsync(
            new AgentRunRequest("MafInterviewQuestionGenerator", InterviewInstructions.QuestionGenerator, genMessages, input.RagTools, rounds),
            cancellationToken))
        {
            rawQuestions.Append(update.TextDelta);
        }

        var questions = validator.ValidateQuestions(
            parser.ParseInterviewQuestionDrafts(rawQuestions.ToString()),
            input.QuestionCount,
            input.MixMode,
            input.PreviousAskedTitles);

        if (questions.Count < input.QuestionCount)
        {
            var alreadyPicked = questions.Select(q => q.Title).Concat(input.PreviousAskedTitles).ToList();
            var synthMessages = new List<ChatMessage>(genMessages)
            {
                new(ChatRole.User, $"Stop calling tools and output ONLY a valid JSON question list with {input.QuestionCount} brand-new questions that do not repeat any of: {string.Join("; ", alreadyPicked)}")
            };

            var synthRaw = new StringBuilder();
            await foreach (var update in agentRunner.RunStreamingAsync(
                new AgentRunRequest("MafInterviewQuestionSynthesizer", InterviewInstructions.QuestionGenerator, synthMessages, [], 1),
                cancellationToken))
            {
                synthRaw.Append(update.TextDelta);
            }

            var synthQuestions = validator.ValidateQuestions(
                parser.ParseInterviewQuestionDrafts(synthRaw.ToString()),
                input.QuestionCount,
                input.MixMode,
                input.PreviousAskedTitles);
            if (synthQuestions.Count > questions.Count) questions = synthQuestions;
        }

        if (questions.Count == 0)
        {
            throw new InvalidOperationException("模型未能按约定格式生成面试题单，请稍后重试或补充考察主题。");
        }

        return new GenerateInterviewQuestionsOutput(
            Title: input.Title,
            MixMode: input.MixMode,
            TopicFocus: input.CustomInput ?? string.Join("、", input.SuggestedTopics),
            UserPreference: input.CustomInput,
            Questions: questions);
    }
}
