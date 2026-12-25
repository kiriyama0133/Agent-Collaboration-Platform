using System.Text.Json;
using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层 LLM 结构化输出解析器：
/// 仅负责将不可靠的 LLM 原始文本（可能混杂 DSML 标记、Markdown 围栏或多余说明）转换为结构化输入草稿。
/// 不依赖任何前端 API 响应 DTO，也不执行应用层业务规则校验。
/// </summary>
public sealed class LlmStructuredOutputParser : ILlmStructuredOutputParser
{
    private static readonly JsonSerializerOptions LooseJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public string SanitizePlainText(string? rawText) =>
        StudyJsonExtractor.Sanitize(rawText);

    public ParseResult<ParsedStudyCurriculumDraft> ParseCurriculum(string? rawText)
    {
        var json = StudyJsonExtractor.ExtractJsonObject(rawText);
        if (json is null)
        {
            return ParseResult<ParsedStudyCurriculumDraft>.Fail("未在模型输出中找到合法的 JSON 课程大纲对象");
        }

        try
        {
            var schema = JsonSerializer.Deserialize<RawStudyCurriculumSchema>(json, LooseJsonOptions);
            if (schema is null)
            {
                return ParseResult<ParsedStudyCurriculumDraft>.Fail("课程大纲 JSON 反序列化为空");
            }

            var units = (schema.Units ?? [])
                .Select(u => new ParsedStudyUnitDraft(
                    u.Id,
                    u.Concept,
                    u.Objective,
                    u.Prerequisites ?? [],
                    u.PresentationType))
                .ToList();

            var nodes = (schema.Graph?.Nodes ?? [])
                .Select(n => new ParsedStudyGraphNodeDraft(n.Id, n.Label, n.Summary, n.UnitId))
                .ToList();

            var edges = (schema.Graph?.Edges ?? [])
                .Select(e => new ParsedStudyGraphEdgeDraft(e.From, e.To, e.Label))
                .ToList();

            return ParseResult<ParsedStudyCurriculumDraft>.Ok(new ParsedStudyCurriculumDraft(
                schema.LearningObjective,
                schema.Summary,
                units,
                nodes,
                edges,
                schema.Question));
        }
        catch (JsonException ex)
        {
            return ParseResult<ParsedStudyCurriculumDraft>.Fail($"课程大纲 JSON 格式错误: {ex.Message}");
        }
    }

    public ParseResult<ParsedStudyEvaluationDraft> ParseEvaluation(string? rawText)
    {
        var json = StudyJsonExtractor.ExtractJsonObject(rawText);
        if (json is null)
        {
            return ParseResult<ParsedStudyEvaluationDraft>.Fail("未在模型输出中找到合法的 JSON 理解度评估对象");
        }

        try
        {
            var schema = JsonSerializer.Deserialize<RawStudyEvaluationSchema>(json, LooseJsonOptions);
            if (schema is null)
            {
                return ParseResult<ParsedStudyEvaluationDraft>.Fail("理解度评估 JSON 反序列化为空");
            }

            return ParseResult<ParsedStudyEvaluationDraft>.Ok(new ParsedStudyEvaluationDraft(
                schema.Intent,
                schema.Mastery,
                schema.Strengths,
                schema.Gaps,
                schema.NextAction,
                schema.BriefFeedback));
        }
        catch (JsonException ex)
        {
            return ParseResult<ParsedStudyEvaluationDraft>.Fail($"理解度评估 JSON 格式错误: {ex.Message}");
        }
    }

    public ParsedPlanDraft? TryParsePlanDraft(string? rawText)
    {
        var json = ExtractJsonObject(rawText);
        if (json is null) return null;

        try
        {
            var schema = JsonSerializer.Deserialize<RawPlanSchema>(json, LooseJsonOptions);
            if (schema is null) return null;

            var steps = (schema.Steps ?? [])
                .Select(s => new ParsedPlanStepDraft(s.Id, s.Title, s.Description))
                .ToList();
            var options = (schema.Options ?? [])
                .Select(o => new ParsedPlanOptionDraft(o.Id, o.Label, o.Description, o.Recommended))
                .ToList();

            return new ParsedPlanDraft(schema.Title, schema.Summary, steps, schema.Question, options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public ParsedInterviewSetupDraft? TryParseInterviewSetupDraft(string? rawText)
    {
        var json = ExtractJsonObject(rawText);
        if (json is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            int? recommendedCount = root.TryGetProperty("recommendedCount", out var rc) && rc.TryGetInt32(out var rcv)
                ? rcv
                : null;

            var topics = new List<string>();
            if (root.TryGetProperty("suggestedTopics", out var st) && st.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in st.EnumerateArray())
                {
                    if (el.GetString() is { Length: > 0 } s) topics.Add(s);
                }
            }

            return new ParsedInterviewSetupDraft(
                GetString(root, "title"),
                GetString(root, "summary"),
                recommendedCount,
                GetString(root, "recommendedMixMode"),
                topics,
                GetString(root, "question"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public IReadOnlyList<ParsedInterviewQuestionDraft> ParseInterviewQuestionDrafts(string? rawText)
    {
        var json = ExtractJsonObject(rawText);
        if (json is null) return [];

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("questions", out var arr)
                || arr.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var list = new List<ParsedInterviewQuestionDraft>();
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                list.Add(new ParsedInterviewQuestionDraft(
                    GetString(item, "type"),
                    GetString(item, "title"),
                    GetString(item, "topic"),
                    GetString(item, "sourceRef"),
                    GetString(item, "filePath")));
            }
            return list;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public ParsedInterviewEvaluationDraft? TryParseInterviewEvaluationDraft(string? rawText)
    {
        var json = ExtractJsonObject(rawText);
        if (json is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            int? score = root.TryGetProperty("score", out var s) && s.TryGetInt32(out var sv) ? sv : null;
            var needFollowUp = root.TryGetProperty("needFollowUp", out var nf) && nf.ValueKind == JsonValueKind.True;

            return new ParsedInterviewEvaluationDraft(
                score,
                GetString(root, "strengths"),
                GetString(root, "gaps"),
                needFollowUp,
                GetString(root, "followUpQuestion"),
                GetString(root, "briefFeedback"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ExtractJsonObject(string? raw) =>
        StudyJsonExtractor.ExtractJsonObject(raw);

    private static string? GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private sealed record RawPlanStep(string? Id, string? Title, string? Description);
    private sealed record RawPlanOption(string? Id, string? Label, string? Description, bool Recommended);
    private sealed record RawPlanSchema(string? Title, string? Summary, List<RawPlanStep>? Steps, string? Question, List<RawPlanOption>? Options);
}
