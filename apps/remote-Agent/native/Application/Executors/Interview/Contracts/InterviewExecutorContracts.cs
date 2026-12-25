using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Services;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application.Executors.Interview.Contracts;

public sealed record BuildInterviewSetupInput(
    IReadOnlyList<ChatMessage> IsolatedSetupMessages,
    IReadOnlyList<IAgentTool> RagTools,
    bool RagAvailable,
    int MaxRounds) : IInputType;

public sealed record BuildInterviewSetupOutput(
    InterviewSetupProposalDto Proposal) : IOutputType;

public sealed record GenerateInterviewQuestionsInput(
    string Title,
    int QuestionCount,
    string MixMode,
    IReadOnlyList<string> SuggestedTopics,
    string? CustomInput,
    IReadOnlyList<string> PreviousAskedTitles,
    IReadOnlyList<IAgentTool> RagTools,
    int MaxRounds) : IInputType;

public sealed record GenerateInterviewQuestionsOutput(
    string Title,
    string MixMode,
    string TopicFocus,
    string? UserPreference,
    IReadOnlyList<InterviewQuestionDto> Questions) : IOutputType;

public sealed record EvaluateInterviewAnswerInput(
    InterviewQuestionDto Question,
    int TotalCount,
    bool FollowUpUsed,
    bool IsCodeSubmitShortcut,
    string LatestUserPrompt,
    IReadOnlyList<ChatMessage> CurrentQuestionMessages,
    IReadOnlyList<IAgentTool> AllTools,
    int MaxRounds) : IInputType;

public sealed record EvaluateInterviewAnswerOutput(
    InterviewEvaluationResult Evaluation) : IOutputType;

public sealed record PresentInterviewQuestionInput(
    InterviewStateDto InterviewState,
    IReadOnlyList<IAgentTool> AllTools,
    int MaxRounds,
    string? McpServerInstructions) : IInputType;

public sealed record PresentInterviewQuestionOutput(
    string FullText,
    string? ResolvedFilePath) : IOutputType;

public sealed record PresentInterviewReportInput(
    InterviewStateDto CompletedState,
    string? McpServerInstructions) : IInputType;

public sealed record PresentInterviewReportOutput(
    string Report) : IOutputType;

public sealed record GiveInterviewHintInput(
    InterviewQuestionDto Question,
    int TotalCount,
    IReadOnlyList<ChatMessage> CurrentQuestionMessages,
    IReadOnlyList<IAgentTool> AllTools,
    int MaxRounds,
    string? McpServerInstructions) : IInputType;

public sealed record GiveInterviewHintOutput(
    string HintText) : IOutputType;
