namespace Maf.Agent.Application.Services;

/// <summary>
/// Study 课程大纲应用层校验与规范化服务：
/// 将基础设施层解析出的 <see cref="ParsedStudyCurriculumDraft"/> 校验、补全业务默认值并规范化知识依赖图，
/// 同时承载解析失败时的应用层业务降级策略。
/// </summary>
public sealed class CurriculumValidator
{
    public StudyPlanProposalDto? TryValidate(ParsedStudyCurriculumDraft? draft)
    {
        if (draft is null || draft.Units.Count == 0) return null;

        var units = draft.Units
            .Where(u => !string.IsNullOrWhiteSpace(u.Concept))
            .Select((u, idx) => new StudyUnitDto(
                Id: string.IsNullOrWhiteSpace(u.Id) ? $"u{idx + 1}" : u.Id!.Trim(),
                Concept: u.Concept!.Trim(),
                Objective: (u.Objective ?? string.Empty).Trim(),
                Prerequisites: u.Prerequisites.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList(),
                PresentationType: string.IsNullOrWhiteSpace(u.PresentationType) ? "mermaid_flow" : u.PresentationType!.Trim(),
                Mastery: "not_started"))
            .ToList();

        if (units.Count == 0) return null;

        var graph = NormalizeGraph(draft.GraphNodes, draft.GraphEdges, units);
        return new StudyPlanProposalDto(
            RequestId: Guid.NewGuid().ToString("N"),
            LearningObjective: string.IsNullOrWhiteSpace(draft.LearningObjective) ? "主题深度学习路线" : draft.LearningObjective.Trim(),
            Summary: string.IsNullOrWhiteSpace(draft.Summary) ? "已按依赖关系拆解为渐进式学习单元。" : draft.Summary.Trim(),
            Units: units,
            Graph: graph,
            Question: string.IsNullOrWhiteSpace(draft.Question)
                ? "请确认学习路线：可取消勾选已掌握的单元、点选起点，或补充自定义侧重点。"
                : draft.Question.Trim());
    }

    public StudyPlanProposalDto ValidateOrFallback(ParsedStudyCurriculumDraft? draft, string sanitizedRawText)
    {
        var validated = TryValidate(draft);
        if (validated is not null) return validated;

        var fallbackUnits = new List<StudyUnitDto>
        {
            new("u1", "全局定位与核心职责", "理解该主题在系统中的位置与解决的问题", [], "mermaid_flow", "not_started"),
            new("u2", "核心流程与源码机制", "串联关键数据结构与运行期调用链", ["u1"], "mermaid_sequence", "not_started"),
            new("u3", "边界条件与工程迁移", "掌握并发/异常边界并应用到新场景", ["u2"], "code_walkthrough", "not_started")
        };

        return new StudyPlanProposalDto(
            RequestId: Guid.NewGuid().ToString("N"),
            LearningObjective: "结构化渐进学习路线",
            Summary: string.IsNullOrWhiteSpace(sanitizedRawText)
                ? "已生成三阶段脚手架学习路线。"
                : sanitizedRawText[..Math.Min(300, sanitizedRawText.Length)],
            Units: fallbackUnits,
            Graph: NormalizeGraph([], [], fallbackUnits),
            Question: "请确认学习路线：可取消勾选已掌握的单元、点选起点，或补充自定义侧重点。");
    }

    private static StudyKnowledgeGraphDto NormalizeGraph(
        IReadOnlyList<ParsedStudyGraphNodeDraft> rawNodes,
        IReadOnlyList<ParsedStudyGraphEdgeDraft> rawEdges,
        List<StudyUnitDto> units)
    {
        var nodes = rawNodes
            .Where(n => !string.IsNullOrWhiteSpace(n.Id) && !string.IsNullOrWhiteSpace(n.Label))
            .Select(n => new StudyGraphNodeDto(
                n.Id!.Trim(),
                n.Label!.Trim(),
                (n.Summary ?? string.Empty).Trim(),
                string.IsNullOrWhiteSpace(n.UnitId) ? n.Id!.Trim() : n.UnitId!.Trim()))
            .ToList();

        if (nodes.Count == 0)
        {
            nodes = units.Select(u => new StudyGraphNodeDto(u.Id, u.Concept, u.Objective, u.Id)).ToList();
        }

        var nodeIdSet = nodes.Select(n => n.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var edges = rawEdges
            .Where(e => !string.IsNullOrWhiteSpace(e.From) && !string.IsNullOrWhiteSpace(e.To)
                && nodeIdSet.Contains(e.From!.Trim()) && nodeIdSet.Contains(e.To!.Trim()))
            .Select(e => new StudyGraphEdgeDto(e.From!.Trim(), e.To!.Trim(), string.IsNullOrWhiteSpace(e.Label) ? null : e.Label!.Trim()))
            .ToList();

        if (edges.Count == 0 && nodes.Count > 1)
        {
            for (var i = 0; i < nodes.Count - 1; i++)
            {
                edges.Add(new StudyGraphEdgeDto(nodes[i].Id, nodes[i + 1].Id, "进阶"));
            }
        }

        return new StudyKnowledgeGraphDto(nodes, edges);
    }
}
