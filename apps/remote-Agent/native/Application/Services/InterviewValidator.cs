namespace Maf.Agent.Application.Services;

public sealed record InterviewEvaluationResult(
    int Score,
    string Strengths,
    string Gaps,
    bool NeedFollowUp,
    string? FollowUpQuestion,
    string BriefFeedback);

/// <summary>
/// Interview 模式应用层校验器：
/// 负责将基础设施解析出的草稿转换为经过业务校验的面试配置、去重题单与评审结果。
/// </summary>
public sealed class InterviewValidator
{
    public InterviewSetupProposalDto BuildSetupProposal(ParsedInterviewSetupDraft? draft, bool ragAvailable)
    {
        var reqId = Guid.NewGuid().ToString("N");
        if (draft is not null)
        {
            var title = string.IsNullOrWhiteSpace(draft.Title) ? "技术模拟面试" : draft.Title.Trim();
            var summary = string.IsNullOrWhiteSpace(draft.Summary)
                ? (ragAvailable ? "将结合你的本地知识库资料进行抽题与评审。" : "未检测到知识库检索工具，将由模型结合你的主题直接出题。")
                : draft.Summary.Trim();
            var count = InterviewStateRepository.NormalizeCount(draft.RecommendedCount ?? 5);
            var mix = InterviewStateRepository.NormalizeMixMode(draft.RecommendedMixMode);
            var question = string.IsNullOrWhiteSpace(draft.Question)
                ? "请确认本次面试的抽题数量、题型配比与考察侧重点："
                : draft.Question.Trim();
            return new InterviewSetupProposalDto(reqId, title, summary, count, mix, draft.SuggestedTopics, ragAvailable, question);
        }

        return new InterviewSetupProposalDto(
            RequestId: reqId,
            Title: "技术模拟面试",
            Summary: ragAvailable
                ? "已就绪本地知识库检索，将优先从你收录的笔记资料中抽题并安排手写编码环节。"
                : "当前未检测到知识库插件，将由模型结合你的需求直接出题。",
            RecommendedCount: 5,
            RecommendedMixMode: "mixed",
            SuggestedTopics: [],
            RagAvailable: ragAvailable,
            Question: "请设置抽选题目数量与题型配比，确认后开始面试：");
    }

    public List<InterviewQuestionDto> ValidateQuestions(
        IReadOnlyList<ParsedInterviewQuestionDraft> drafts,
        int expectedCount,
        string mixMode,
        IReadOnlyList<string> excludedTitles)
    {
        var blockedKeys = new HashSet<string>(
            excludedTitles.Select(InterviewStateRepository.NormalizeTitleKey).Where(k => k.Length > 0),
            StringComparer.Ordinal);
        var list = new List<InterviewQuestionDto>();
        var idx = 1;

        foreach (var item in drafts)
        {
            if (list.Count >= expectedCount) break;
            var title = item.Title?.Trim();
            if (string.IsNullOrWhiteSpace(title)) continue;
            var key = InterviewStateRepository.NormalizeTitleKey(title);
            if (key.Length > 0 && !blockedKeys.Add(key)) continue;

            var rawType = item.Type?.Trim().ToLowerInvariant();
            var type = mixMode == "coding"
                ? "coding"
                : mixMode == "theory"
                    ? "theory"
                    : (rawType == "coding" ? "coding" : "theory");
            var topic = string.IsNullOrWhiteSpace(item.Topic) ? "综合" : item.Topic.Trim();
            var sourceRef = string.IsNullOrWhiteSpace(item.SourceRef) ? null : item.SourceRef.Trim();
            var filePath = type == "coding"
                ? (string.IsNullOrWhiteSpace(item.FilePath) ? $"interview/q{idx:D2}-coding.ts" : item.FilePath.Trim())
                : null;

            list.Add(new InterviewQuestionDto(
                Id: $"q{idx}",
                Index: idx,
                Type: type,
                Title: title,
                Topic: topic,
                SourceRef: sourceRef,
                FilePath: filePath));
            idx++;
        }

        return list;
    }

    public InterviewEvaluationResult ValidateEvaluation(
        ParsedInterviewEvaluationDraft? draft,
        string sanitizedRaw,
        bool followUpAlreadyUsed)
    {
        if (draft is not null)
        {
            var score = Math.Clamp(draft.Score ?? 7, 0, 10);
            var strengths = string.IsNullOrWhiteSpace(draft.Strengths) ? "核心思路正确" : draft.Strengths.Trim();
            var gaps = draft.Gaps?.Trim() ?? string.Empty;
            var needFollowUp = !followUpAlreadyUsed && draft.NeedFollowUp;
            var followQ = string.IsNullOrWhiteSpace(draft.FollowUpQuestion) ? null : draft.FollowUpQuestion.Trim();
            var feedback = string.IsNullOrWhiteSpace(draft.BriefFeedback) ? "回答较清晰，建议进一步关注边界条件。" : draft.BriefFeedback.Trim();
            return new InterviewEvaluationResult(score, strengths, gaps, needFollowUp, followQ, feedback);
        }

        return new InterviewEvaluationResult(
            7,
            "已完成作答",
            string.Empty,
            false,
            null,
            string.IsNullOrEmpty(sanitizedRaw) ? "已完成本题评审。" : sanitizedRaw);
    }
}
