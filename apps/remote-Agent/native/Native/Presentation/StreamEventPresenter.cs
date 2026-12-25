using System.Text.Json;
using System.Text.Json.Serialization;
using Maf.Agent.Application;

namespace Maf.Agent.Native.Presentation;

/// <summary>
/// Presentation（N-API 边界）层响应映射器：
/// 负责将 Application 层的内部用例模型（Proposal / State / StreamEvent）映射为前端消费的 API 传输 DTO，
/// 使 Infrastructure 与 Application 层均不感知前端传输协议字段命名。
/// </summary>
internal static class StreamEventPresenter
{
    public static ChatStreamWireEvent ToWire(ChatStreamEvent evt) => new()
    {
        Event = evt.Event,
        Content = evt.Content,
        ToolCallId = evt.ToolCallId,
        ToolName = evt.ToolName,
        Args = evt.Args,
        Result = evt.Result,
        DurationMs = evt.DurationMs,
        Failed = evt.Failed,
        Code = evt.Code,
        Message = evt.Message,
        Model = evt.Model,
        Round = evt.Round,
        InputTokens = evt.InputTokens,
        OutputTokens = evt.OutputTokens,
        CachedInputTokens = evt.CachedInputTokens,
        ReasoningTokens = evt.ReasoningTokens,
        EstimatedInputTokens = evt.EstimatedInputTokens,
        BudgetTokens = evt.BudgetTokens,
        DroppedMessages = evt.DroppedMessages,
        Plan = evt.Plan is null ? null : ToWire(evt.Plan),
        PlanDecision = evt.PlanDecision,
        StudyPlan = evt.StudyPlan is null ? null : ToWire(evt.StudyPlan),
        StudyPlanDecision = evt.StudyPlanDecision,
        StudyState = evt.StudyState is null ? null : ToWire(evt.StudyState),
        InterviewSetup = evt.InterviewSetup is null ? null : ToWire(evt.InterviewSetup),
        InterviewSetupDecision = evt.InterviewSetupDecision,
        InterviewState = evt.InterviewState is null ? null : ToWire(evt.InterviewState)
    };

    public static PlanProposalWireDto ToWire(PlanProposalDto model) => new(
        model.RequestId,
        model.Title,
        model.Summary,
        model.Steps.Select(s => new PlanStepWireDto(s.Id, s.Title, s.Description)).ToList(),
        model.Question,
        model.Options.Select(o => new PlanOptionWireDto(o.Id, o.Label, o.Description, o.Recommended)).ToList());

    public static StudyPlanProposalWireDto ToWire(StudyPlanProposalDto model) => new(
        model.RequestId,
        model.LearningObjective,
        model.Summary,
        model.Units.Select(ToWire).ToList(),
        ToWire(model.Graph),
        model.Question);

    public static StudyStateWireDto ToWire(StudyStateDto model) => new(
        model.LearningObjective,
        model.Phase,
        model.Units.Select(ToWire).ToList(),
        ToWire(model.Graph),
        model.CurrentUnitIndex,
        model.CurrentAction,
        model.LastQuestion,
        model.UserPreference);

    public static InterviewSetupProposalWireDto ToWire(InterviewSetupProposalDto model) => new(
        model.RequestId,
        model.Title,
        model.Summary,
        model.RecommendedCount,
        model.RecommendedMixMode,
        model.SuggestedTopics,
        model.RagAvailable,
        model.Question);

    public static InterviewStateWireDto ToWire(InterviewStateDto model) => new(
        model.Title,
        model.Phase,
        model.QuestionCount,
        model.MixMode,
        model.TopicFocus,
        model.Questions.Select(q => new InterviewQuestionWireDto(
            q.Id, q.Index, q.Type, q.Title, q.Topic, q.SourceRef, q.FilePath, q.Status, q.Score, q.Feedback)).ToList(),
        model.CurrentIndex,
        model.FollowUpUsed,
        model.UserPreference);

    private static StudyUnitWireDto ToWire(StudyUnitDto u) =>
        new(u.Id, u.Concept, u.Objective, u.Prerequisites, u.PresentationType, u.Mastery, u.WeakPoints);

    private static StudyKnowledgeGraphWireDto ToWire(StudyKnowledgeGraphDto g) => new(
        g.Nodes.Select(n => new StudyGraphNodeWireDto(n.Id, n.Label, n.Summary, n.UnitId)).ToList(),
        g.Edges.Select(e => new StudyGraphEdgeWireDto(e.From, e.To, e.Label)).ToList());
}

internal sealed record PlanStepWireDto(string Id, string Title, string Description);
internal sealed record PlanOptionWireDto(string Id, string Label, string Description, bool Recommended);
internal sealed record PlanProposalWireDto(
    string RequestId,
    string Title,
    string Summary,
    IReadOnlyList<PlanStepWireDto> Steps,
    string Question,
    IReadOnlyList<PlanOptionWireDto> Options);

internal sealed record StudyUnitWireDto(
    string Id,
    string Concept,
    string Objective,
    IReadOnlyList<string> Prerequisites,
    string PresentationType,
    string Mastery,
    string? WeakPoints);

internal sealed record StudyGraphNodeWireDto(string Id, string Label, string Summary, string? UnitId);
internal sealed record StudyGraphEdgeWireDto(string From, string To, string? Label);
internal sealed record StudyKnowledgeGraphWireDto(
    IReadOnlyList<StudyGraphNodeWireDto> Nodes,
    IReadOnlyList<StudyGraphEdgeWireDto> Edges);

internal sealed record StudyPlanProposalWireDto(
    string RequestId,
    string LearningObjective,
    string Summary,
    IReadOnlyList<StudyUnitWireDto> Units,
    StudyKnowledgeGraphWireDto Graph,
    string Question);

internal sealed record StudyStateWireDto(
    string LearningObjective,
    string Phase,
    IReadOnlyList<StudyUnitWireDto> Units,
    StudyKnowledgeGraphWireDto Graph,
    int CurrentUnitIndex,
    string CurrentAction,
    string? LastQuestion,
    string? UserPreference);

internal sealed record InterviewQuestionWireDto(
    string Id,
    int Index,
    string Type,
    string Title,
    string Topic,
    string? SourceRef,
    string? FilePath,
    string Status,
    int? Score,
    string? Feedback);

internal sealed record InterviewSetupProposalWireDto(
    string RequestId,
    string Title,
    string Summary,
    int RecommendedCount,
    string RecommendedMixMode,
    IReadOnlyList<string> SuggestedTopics,
    bool RagAvailable,
    string Question);

internal sealed record InterviewStateWireDto(
    string Title,
    string Phase,
    int QuestionCount,
    string MixMode,
    string? TopicFocus,
    IReadOnlyList<InterviewQuestionWireDto> Questions,
    int CurrentIndex,
    bool FollowUpUsed,
    string? UserPreference);

internal sealed class ChatStreamWireEvent
{
    [JsonPropertyName("event")]
    public required string Event { get; init; }

    [JsonPropertyName("content")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Content { get; init; }

    [JsonPropertyName("toolCallId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; init; }

    [JsonPropertyName("toolName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolName { get; init; }

    [JsonPropertyName("args")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Args { get; init; }

    [JsonPropertyName("result")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Result { get; init; }

    [JsonPropertyName("durationMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; init; }

    [JsonPropertyName("failed")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Failed { get; init; }

    [JsonPropertyName("code")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Code { get; init; }

    [JsonPropertyName("message")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    [JsonPropertyName("model")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    [JsonPropertyName("round")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Round { get; init; }

    [JsonPropertyName("inputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? InputTokens { get; init; }

    [JsonPropertyName("outputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? OutputTokens { get; init; }

    [JsonPropertyName("cachedInputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CachedInputTokens { get; init; }

    [JsonPropertyName("reasoningTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ReasoningTokens { get; init; }

    [JsonPropertyName("estimatedInputTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? EstimatedInputTokens { get; init; }

    [JsonPropertyName("budgetTokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BudgetTokens { get; init; }

    [JsonPropertyName("droppedMessages")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DroppedMessages { get; init; }

    [JsonPropertyName("plan")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanProposalWireDto? Plan { get; init; }

    [JsonPropertyName("planDecision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanDecisionDto? PlanDecision { get; init; }

    [JsonPropertyName("studyPlan")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyPlanProposalWireDto? StudyPlan { get; init; }

    [JsonPropertyName("studyPlanDecision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyPlanDecisionDto? StudyPlanDecision { get; init; }

    [JsonPropertyName("studyState")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyStateWireDto? StudyState { get; init; }

    [JsonPropertyName("interviewSetup")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterviewSetupProposalWireDto? InterviewSetup { get; init; }

    [JsonPropertyName("interviewSetupDecision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterviewSetupDecisionDto? InterviewSetupDecision { get; init; }

    [JsonPropertyName("interviewState")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InterviewStateWireDto? InterviewState { get; init; }
}
