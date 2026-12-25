namespace Maf.Agent.Application;

/// <summary>
/// 基础设施层从不可靠 LLM 原始文本中解析出的结构化草稿输入模型（不含前端响应 DTO，也不含应用层业务校验）。
/// </summary>
public sealed record ParsedPlanStepDraft(string? Id, string? Title, string? Description);
public sealed record ParsedPlanOptionDraft(string? Id, string? Label, string? Description, bool Recommended);
public sealed record ParsedPlanDraft(
    string? Title,
    string? Summary,
    IReadOnlyList<ParsedPlanStepDraft> Steps,
    string? Question,
    IReadOnlyList<ParsedPlanOptionDraft> Options);

public sealed record ParsedStudyUnitDraft(
    string? Id,
    string? Concept,
    string? Objective,
    IReadOnlyList<string> Prerequisites,
    string? PresentationType);

public sealed record ParsedStudyGraphNodeDraft(string? Id, string? Label, string? Summary, string? UnitId);
public sealed record ParsedStudyGraphEdgeDraft(string? From, string? To, string? Label);

public sealed record ParsedStudyCurriculumDraft(
    string? LearningObjective,
    string? Summary,
    IReadOnlyList<ParsedStudyUnitDraft> Units,
    IReadOnlyList<ParsedStudyGraphNodeDraft> GraphNodes,
    IReadOnlyList<ParsedStudyGraphEdgeDraft> GraphEdges,
    string? Question);

public sealed record ParsedStudyEvaluationDraft(
    string? Intent,
    string? Mastery,
    string? Strengths,
    string? Gaps,
    string? NextAction,
    string? BriefFeedback);

public sealed record ParsedInterviewSetupDraft(
    string? Title,
    string? Summary,
    int? RecommendedCount,
    string? RecommendedMixMode,
    IReadOnlyList<string> SuggestedTopics,
    string? Question);

public sealed record ParsedInterviewQuestionDraft(
    string? Type,
    string? Title,
    string? Topic,
    string? SourceRef,
    string? FilePath);

public sealed record ParsedInterviewEvaluationDraft(
    int? Score,
    string? Strengths,
    string? Gaps,
    bool NeedFollowUp,
    string? FollowUpQuestion,
    string? BriefFeedback);

/// <summary>
/// 基础设施边界抽象：负责把不可靠的 LLM 原始文本解析为结构化草稿输入。
/// Application 层只消费结构化草稿并执行业务校验，不直接处理 JSON 截取或反序列化细节。
/// </summary>
public interface ILlmStructuredOutputParser
{
    string SanitizePlainText(string? rawText);
    ParseResult<ParsedStudyCurriculumDraft> ParseCurriculum(string? rawText);
    ParseResult<ParsedStudyEvaluationDraft> ParseEvaluation(string? rawText);
    ParsedPlanDraft? TryParsePlanDraft(string? rawText);
    ParsedInterviewSetupDraft? TryParseInterviewSetupDraft(string? rawText);
    IReadOnlyList<ParsedInterviewQuestionDraft> ParseInterviewQuestionDrafts(string? rawText);
    ParsedInterviewEvaluationDraft? TryParseInterviewEvaluationDraft(string? rawText);
}
