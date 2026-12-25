using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

public readonly record struct InterviewShortcut(string Kind);

/// <summary>
/// InterviewState 的持久化读写、纯状态机跃迁与面试专属上下文裁切器（无 LLM 副作用，便于单测）。
/// </summary>
public static class InterviewStateRepository
{
    private const int MaxTrackedPastTitles = 60;

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>归一化题目标题用于跨轮去重比对（忽略大小写、空白与常见标点）。</summary>
    public static string NormalizeTitleKey(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var sb = new StringBuilder(title.Length);
        foreach (var ch in title.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// 汇总本会话历史已考过的所有题目标题（合并上一轮状态里的 PreviousAskedTitles 与 Questions），
    /// 供新一轮出题去重，避免跨轮重复抽题。
    /// </summary>
    public static IReadOnlyList<string> CollectPreviousAskedTitles(InterviewStateDto? previous, int maxCount = MaxTrackedPastTitles)
    {
        if (previous is null) return [];

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<string>();

        void AddIfNew(string? raw)
        {
            var trimmed = raw?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) return;
            var key = NormalizeTitleKey(trimmed);
            if (string.IsNullOrEmpty(key) || !seen.Add(key)) return;
            ordered.Add(trimmed);
        }

        if (previous.PreviousAskedTitles is not null)
        {
            foreach (var title in previous.PreviousAskedTitles) AddIfNew(title);
        }
        foreach (var q in previous.Questions) AddIfNew(q.Title);

        if (ordered.Count <= maxCount) return ordered;
        return ordered.Skip(ordered.Count - maxCount).ToList();
    }

    /// <summary>
    /// 为新一轮面试开场规划/出题构造隔离上下文：
    /// 彻底丢弃上一轮已完成面试的冗长历史对话，只保留本次用户输入与结构化的「已考题目去重清单」。
    /// </summary>
    public static List<ChatMessage> BuildSetupContext(string latestUserPrompt, IReadOnlyList<string> previousAskedTitles)
    {
        var prompt = string.IsNullOrWhiteSpace(latestUserPrompt)
            ? "请开始一轮新的前端技术模拟面试。"
            : latestUserPrompt.Trim();

        if (previousAskedTitles.Count == 0)
        {
            return [new ChatMessage(ChatRole.User, prompt)];
        }

        var exclusionList = string.Join("\n", previousAskedTitles.Select((t, i) => $"{i + 1}. {t}"));
        return
        [
            new ChatMessage(ChatRole.User, $"""
                {prompt}

                【本会话历史已考题目去重清单（严禁重复或换壳复出，必须抽取全新知识点与题目）】：
                {exclusionList}
                """)
        ];
    }

    /// <summary>
    /// 面试进行中按当前题裁切上下文：仅保留当前题相关的最近对话（首次作答/请求提示取末尾 2 条，追问作答取末尾 4 条），
    /// 防止历史已完成题目或上一轮面试内容污染评审与提示。
    /// </summary>
    public static List<ChatMessage> SliceCurrentQuestionContext(
        IReadOnlyList<ChatMessage> baseMessages,
        bool followUpUsed)
    {
        if (baseMessages.Count == 0) return [];
        var maxMessages = followUpUsed ? 4 : 2;
        if (baseMessages.Count <= maxMessages) return [.. baseMessages];
        return baseMessages.Skip(baseMessages.Count - maxMessages).ToList();
    }

    /// <summary>为出题阶段构造零历史污染的干净消息上下文。</summary>
    public static List<ChatMessage> BuildPresentationContext(
        InterviewQuestionDto question,
        int totalCount,
        string? userPreference)
    {
        var pref = string.IsNullOrWhiteSpace(userPreference) ? string.Empty : $"\n候选人偏好：{userPreference.Trim()}";
        return
        [
            new ChatMessage(ChatRole.User, $"请出第 {question.Index}/{totalCount} 题：{question.Title}（类型：{question.Type}，知识点：{question.Topic}）{pref}")
        ];
    }

    /// <summary>为最终面试评估报告构造零历史污染的干净消息上下文。</summary>
    public static List<ChatMessage> BuildReportContext(InterviewStateDto state) =>
        [new ChatMessage(ChatRole.User, $"请基于本次「{state.Title}」的逐题评估记录生成最终模拟面试评估报告。")];

    public static async Task<InterviewStateDto?> LoadAsync(
        ISessionStore store,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var raw = await store.GetInterviewStateJsonAsync(conversationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            return JsonSerializer.Deserialize<InterviewStateDto>(raw, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static Task SaveAsync(
        ISessionStore store,
        Guid conversationId,
        InterviewStateDto state,
        CancellationToken cancellationToken)
        => store.SaveInterviewStateJsonAsync(conversationId, JsonSerializer.Serialize(state, JsonOptions), cancellationToken);

    /// <summary>识别前端面试快捷指令：[INTERVIEW_ACTION:submit_code|hint|skip|finish]。</summary>
    public static InterviewShortcut? TryParseShortcut(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return null;
        var trimmed = prompt.Trim();
        const string prefix = "[INTERVIEW_ACTION:";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var end = trimmed.IndexOf(']');
        if (end <= prefix.Length) return null;

        var body = trimmed[prefix.Length..end].Trim().ToLowerInvariant();
        return body switch
        {
            "submit_code" => new InterviewShortcut("submit_code"),
            "hint" => new InterviewShortcut("hint"),
            "skip" => new InterviewShortcut("skip"),
            "finish" => new InterviewShortcut("finish"),
            _ => null
        };
    }

    public static string NormalizeMixMode(string? raw) => (raw ?? "mixed").Trim().ToLowerInvariant() switch
    {
        "coding" => "coding",
        "theory" => "theory",
        _ => "mixed"
    };

    public static int NormalizeCount(int count) => Math.Clamp(count <= 0 ? 5 : count, 1, 15);

    public static InterviewStateDto SetCurrentFilePath(InterviewStateDto current, string filePath)
    {
        var questions = current.Questions.ToList();
        if (current.CurrentIndex >= 0 && current.CurrentIndex < questions.Count)
        {
            questions[current.CurrentIndex] = questions[current.CurrentIndex] with { FilePath = filePath };
        }
        return current with { Questions = questions };
    }

    public static InterviewStateDto MarkFollowUpUsed(InterviewStateDto current) =>
        current with { FollowUpUsed = true };

    public static InterviewStateDto CompleteCurrentAndAdvance(
        InterviewStateDto current,
        string status,
        int? score = null,
        string? feedback = null)
    {
        var questions = current.Questions.ToList();
        if (current.CurrentIndex >= 0 && current.CurrentIndex < questions.Count)
        {
            questions[current.CurrentIndex] = questions[current.CurrentIndex] with
            {
                Status = status,
                Score = score,
                Feedback = feedback
            };
        }

        var nextIndex = current.CurrentIndex + 1;
        if (nextIndex >= questions.Count)
        {
            return current with
            {
                Phase = "completed",
                Questions = questions,
                FollowUpUsed = false
            };
        }

        questions[nextIndex] = questions[nextIndex] with { Status = "in_progress" };
        return current with
        {
            Phase = "interviewing",
            Questions = questions,
            CurrentIndex = nextIndex,
            FollowUpUsed = false
        };
    }

    public static InterviewStateDto MarkCompleted(InterviewStateDto current) =>
        current with { Phase = "completed", FollowUpUsed = false };
}
