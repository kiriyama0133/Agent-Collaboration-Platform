using Maf.Agent.Application.Abstractions.Workflows;
using Maf.Agent.Application.Services;

namespace Maf.Agent.Application.Executors.Interview.Contracts;

public sealed record BuildInterviewSetupInput(
    IReadOnlyList<TurnMessage> IsolatedSetupMessages,
    bool RagAvailable,
    int MaxRounds,
    Func<string, bool>? ToolFilter = null) : IInputType;

public sealed record BuildInterviewSetupOutput(
    InterviewSetupProposalDto Proposal) : IOutputType;

public sealed record GenerateInterviewQuestionsInput(
    string Title,
    int QuestionCount,
    string MixMode,
    IReadOnlyList<string> SuggestedTopics,
    string? CustomInput,
    IReadOnlyList<string> PreviousAskedTitles,
    int MaxRounds,
    Func<string, bool>? ToolFilter = null) : IInputType;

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
    IReadOnlyList<TurnMessage> CurrentQuestionMessages,
    int MaxRounds) : IInputType;

public sealed record EvaluateInterviewAnswerOutput(
    InterviewEvaluationResult Evaluation) : IOutputType;

public sealed record PresentInterviewQuestionInput(
    InterviewStateDto InterviewState,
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
    IReadOnlyList<TurnMessage> CurrentQuestionMessages,
    int MaxRounds,
    string? McpServerInstructions) : IInputType;

public sealed record GiveInterviewHintOutput(
    string HintText) : IOutputType;
