using System.Text.Json.Serialization;

namespace Maf.Agent.Application;

public sealed record StudyGraphNodeDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("unitId")] string? UnitId = null);

public sealed record StudyGraphEdgeDto(
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] string To,
    [property: JsonPropertyName("label")] string? Label = null);

public sealed record StudyKnowledgeGraphDto(
    [property: JsonPropertyName("nodes")] IReadOnlyList<StudyGraphNodeDto> Nodes,
    [property: JsonPropertyName("edges")] IReadOnlyList<StudyGraphEdgeDto> Edges);

public sealed record StudyUnitDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("concept")] string Concept,
    [property: JsonPropertyName("objective")] string Objective,
    [property: JsonPropertyName("prerequisites")] IReadOnlyList<string> Prerequisites,
    [property: JsonPropertyName("presentationType")] string PresentationType,
    [property: JsonPropertyName("mastery")] string Mastery,
    [property: JsonPropertyName("weakPoints")] string? WeakPoints = null);

public sealed record StudyStateDto(
    [property: JsonPropertyName("learningObjective")] string LearningObjective,
    [property: JsonPropertyName("phase")] string Phase,
    [property: JsonPropertyName("units")] IReadOnlyList<StudyUnitDto> Units,
    [property: JsonPropertyName("graph")] StudyKnowledgeGraphDto Graph,
    [property: JsonPropertyName("currentUnitIndex")] int CurrentUnitIndex,
    [property: JsonPropertyName("currentAction")] string CurrentAction,
    [property: JsonPropertyName("lastQuestion")] string? LastQuestion = null,
    [property: JsonPropertyName("userPreference")] string? UserPreference = null);

public sealed record StudyPlanProposalDto(
    [property: JsonPropertyName("requestId")] string RequestId,
    [property: JsonPropertyName("learningObjective")] string LearningObjective,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("units")] IReadOnlyList<StudyUnitDto> Units,
    [property: JsonPropertyName("graph")] StudyKnowledgeGraphDto Graph,
    [property: JsonPropertyName("question")] string Question);

public sealed record StudyPlanDecisionDto(
    [property: JsonPropertyName("approved")] bool Approved,
    [property: JsonPropertyName("skippedUnitIds")] IReadOnlyList<string>? SkippedUnitIds = null,
    [property: JsonPropertyName("startUnitId")] string? StartUnitId = null,
    [property: JsonPropertyName("customInput")] string? CustomInput = null);
