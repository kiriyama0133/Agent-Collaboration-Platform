namespace Maf.Agent.Infrastructure;

/// <summary>
/// 仅供基础设施层 System.Text.Json 反序列化使用的原始 LLM JSON 模型，与 Application Draft 及前端 DTO 严格隔离。
/// </summary>
internal sealed record RawStudyUnitSchema(
    string? Id,
    string? Concept,
    string? Objective,
    List<string>? Prerequisites,
    string? PresentationType);

internal sealed record RawStudyGraphNodeSchema(
    string? Id,
    string? Label,
    string? Summary,
    string? UnitId);

internal sealed record RawStudyGraphEdgeSchema(
    string? From,
    string? To,
    string? Label);

internal sealed record RawStudyGraphSchema(
    List<RawStudyGraphNodeSchema>? Nodes,
    List<RawStudyGraphEdgeSchema>? Edges);

internal sealed record RawStudyCurriculumSchema(
    string? LearningObjective,
    string? Summary,
    List<RawStudyUnitSchema>? Units,
    RawStudyGraphSchema? Graph,
    string? Question);

internal sealed record RawStudyEvaluationSchema(
    string? Intent,
    string? Mastery,
    string? Strengths,
    string? Gaps,
    string? NextAction,
    string? BriefFeedback);
