namespace Maf.Agent.Application.Services;

public enum LearningTransitionOutcome
{
    PresentUnit,
    Synthesize,
    RebuildCurriculum
}

public sealed record LearningTransitionResult(
    LearningTransitionOutcome Outcome,
    StudyStateDto NextState,
    string? Feedback);

public sealed record StudyEvaluationResult(
    string Intent,
    string Mastery,
    string Strengths,
    string Gaps,
    string NextAction,
    string BriefFeedback);

/// <summary>
/// Study 模式学习状态迁移服务抽象：
/// 统一收口快捷指令（hint/source/advance/jump/finish）与理解度评估（new_topic/question/mastered/partial/misconception）的全部状态跃迁规则。
/// </summary>
public interface ILearningStateTransitionService
{
    StudyStateDto InitializeFromDecision(StudyPlanProposalDto proposal, StudyPlanDecisionDto decision);
    LearningTransitionResult ApplyShortcut(StudyStateDto currentState, StudyShortcut shortcut);
    LearningTransitionResult ApplyEvaluation(StudyStateDto currentState, StudyEvaluationResult evaluation, string latestUserPrompt);
}

public sealed class LearningStateTransitionService : ILearningStateTransitionService
{
    public StudyStateDto InitializeFromDecision(StudyPlanProposalDto proposal, StudyPlanDecisionDto decision)
        => StudyStateRepository.InitializeFromDecision(proposal, decision);

    public LearningTransitionResult ApplyShortcut(StudyStateDto currentState, StudyShortcut shortcut) =>
        shortcut.Kind switch
        {
            "hint" => new LearningTransitionResult(
                LearningTransitionOutcome.PresentUnit,
                currentState with { CurrentAction = "give_hint" },
                "学习者主动请求提示，请降低脚手架难度给出关键线索，不要直接剧透最终答案。"),

            "source" => new LearningTransitionResult(
                LearningTransitionOutcome.PresentUnit,
                currentState with { CurrentAction = "code_walkthrough" },
                "学习者希望结合项目真实源码深入理解当前单元，请先用只读工具核对关键代码再对照讲解，并在结尾保留一个检验提问。"),

            "advance" => BuildAdvanceResult(currentState, "学习者已掌握上一单元，请自然承接并开始讲解本单元。"),

            "jump" when !string.IsNullOrWhiteSpace(shortcut.TargetUnitId) => new LearningTransitionResult(
                LearningTransitionOutcome.PresentUnit,
                StudyStateRepository.JumpToUnit(currentState, shortcut.TargetUnitId),
                "学习者主动点击知识图谱跳转到本单元，请直接讲解本单元核心内容与主动回忆提问。"),

            "finish" => new LearningTransitionResult(
                LearningTransitionOutcome.Synthesize,
                currentState with { Phase = "completed", CurrentAction = "review" },
                null),

            _ => new LearningTransitionResult(LearningTransitionOutcome.PresentUnit, currentState, null)
        };

    public LearningTransitionResult ApplyEvaluation(
        StudyStateDto currentState,
        StudyEvaluationResult evaluation,
        string latestUserPrompt)
    {
        if (string.Equals(evaluation.Intent, "new_topic", StringComparison.OrdinalIgnoreCase))
        {
            return new LearningTransitionResult(LearningTransitionOutcome.RebuildCurriculum, currentState, null);
        }

        if (string.Equals(evaluation.Intent, "question", StringComparison.OrdinalIgnoreCase))
        {
            var nextState = currentState with { CurrentAction = "clarify" };
            return new LearningTransitionResult(
                LearningTransitionOutcome.PresentUnit,
                nextState,
                $"学习者在当前单元提出了追问：{latestUserPrompt}。请先清晰回答追问，再把思路平滑拉回当前单元的检验问题。");
        }

        if (string.Equals(evaluation.Mastery, "mastered", StringComparison.OrdinalIgnoreCase))
        {
            var feedback = $"[理解度评估：已掌握] 正确点：{evaluation.Strengths}。简要反馈：{evaluation.BriefFeedback}。请先肯定学习者的回答，再自然过渡到下一单元。";
            return BuildAdvanceResult(currentState, feedback);
        }

        var updated = StudyStateRepository.RecordWeakPoints(
            currentState,
            evaluation.Gaps,
            string.IsNullOrWhiteSpace(evaluation.NextAction) ? "give_hint" : evaluation.NextAction);
        var remediationFeedback =
            $"[理解度评估：{evaluation.Mastery}] 正确点：{evaluation.Strengths}；盲区/误区：{evaluation.Gaps}；建议动作：{updated.CurrentAction}。" +
            "请先肯定答对的部分，再精准指出遗漏或误区，给出脚手架线索或换一个更具体的角度再次提问，暂不推进到下一单元。";

        return new LearningTransitionResult(
            LearningTransitionOutcome.PresentUnit,
            updated,
            remediationFeedback);
    }

    private static LearningTransitionResult BuildAdvanceResult(StudyStateDto currentState, string feedback)
    {
        var advanced = StudyStateRepository.AdvanceUnit(currentState, "mastered");
        var outcome = advanced.Phase == "completed"
            ? LearningTransitionOutcome.Synthesize
            : LearningTransitionOutcome.PresentUnit;
        return new LearningTransitionResult(outcome, advanced, feedback);
    }
}
