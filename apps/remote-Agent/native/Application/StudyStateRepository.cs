using System.Text.Json;

namespace Maf.Agent.Application;

public readonly record struct StudyShortcut(string Kind, string? TargetUnitId = null);

/// <summary>
/// StudyState 的持久化读写与纯状态机跃迁辅助器（无 LLM 副作用，便于单测）。
/// </summary>
public static class StudyStateRepository
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task<StudyStateDto?> LoadAsync(
        ISessionStore store,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var raw = await store.GetStudyStateJsonAsync(conversationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            return JsonSerializer.Deserialize<StudyStateDto>(raw, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static Task SaveAsync(
        ISessionStore store,
        Guid conversationId,
        StudyStateDto state,
        CancellationToken cancellationToken)
        => store.SaveStudyStateJsonAsync(conversationId, JsonSerializer.Serialize(state, JsonOptions), cancellationToken);

    /// <summary>识别前端脚手架快捷指令：[STUDY_ACTION:hint|source|advance|finish|jump:unitId]。</summary>
    public static StudyShortcut? TryParseShortcut(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return null;
        var trimmed = prompt.Trim();
        const string prefix = "[STUDY_ACTION:";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var end = trimmed.IndexOf(']');
        if (end <= prefix.Length) return null;

        var body = trimmed[prefix.Length..end].Trim();
        if (body.StartsWith("jump:", StringComparison.OrdinalIgnoreCase))
        {
            var unitId = body["jump:".Length..].Trim();
            return string.IsNullOrEmpty(unitId) ? null : new StudyShortcut("jump", unitId);
        }

        return body.ToLowerInvariant() switch
        {
            "hint" => new StudyShortcut("hint"),
            "source" => new StudyShortcut("source"),
            "advance" => new StudyShortcut("advance"),
            "finish" => new StudyShortcut("finish"),
            _ => null
        };
    }

    public static StudyStateDto InitializeFromDecision(StudyPlanProposalDto proposal, StudyPlanDecisionDto decision)
    {
        var skipped = (decision.SkippedUnitIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var units = proposal.Units
            .Select(u => skipped.Contains(u.Id) ? u with { Mastery = "skipped" } : u with { Mastery = "not_started" })
            .ToList();

        var startIndex = -1;
        if (!string.IsNullOrWhiteSpace(decision.StartUnitId))
        {
            startIndex = units.FindIndex(u =>
                string.Equals(u.Id, decision.StartUnitId, StringComparison.OrdinalIgnoreCase)
                && u.Mastery != "skipped");
        }

        if (startIndex < 0)
        {
            startIndex = units.FindIndex(u => u.Mastery != "skipped");
        }

        if (startIndex < 0 && units.Count > 0)
        {
            startIndex = 0;
        }

        var phase = startIndex >= 0 && units.Count > 0 ? "learning" : "completed";
        if (startIndex >= 0 && startIndex < units.Count)
        {
            units[startIndex] = units[startIndex] with { Mastery = "in_progress" };
        }

        return new StudyStateDto(
            LearningObjective: proposal.LearningObjective,
            Phase: phase,
            Units: units,
            Graph: proposal.Graph,
            CurrentUnitIndex: Math.Max(0, startIndex),
            CurrentAction: phase == "learning" ? "explain" : "review",
            LastQuestion: null,
            UserPreference: string.IsNullOrWhiteSpace(decision.CustomInput) ? null : decision.CustomInput.Trim());
    }

    public static StudyStateDto AdvanceUnit(StudyStateDto current, string markCurrentAs = "mastered")
    {
        var units = current.Units.ToList();
        if (current.CurrentUnitIndex >= 0 && current.CurrentUnitIndex < units.Count)
        {
            units[current.CurrentUnitIndex] = units[current.CurrentUnitIndex] with { Mastery = markCurrentAs };
        }

        var nextIndex = FindNextPendingUnitIndex(units, current.CurrentUnitIndex + 1);
        if (nextIndex < 0)
        {
            return current with
            {
                Phase = "completed",
                Units = units,
                CurrentAction = "review",
                LastQuestion = null
            };
        }

        units[nextIndex] = units[nextIndex] with { Mastery = "in_progress" };
        return current with
        {
            Phase = "learning",
            Units = units,
            CurrentUnitIndex = nextIndex,
            CurrentAction = "explain",
            LastQuestion = null
        };
    }

    public static StudyStateDto JumpToUnit(StudyStateDto current, string unitId)
    {
        var units = current.Units.ToList();
        var targetIndex = units.FindIndex(u => string.Equals(u.Id, unitId, StringComparison.OrdinalIgnoreCase));
        if (targetIndex < 0) return current;

        if (current.CurrentUnitIndex >= 0 && current.CurrentUnitIndex < units.Count && current.CurrentUnitIndex != targetIndex)
        {
            var prev = units[current.CurrentUnitIndex];
            if (prev.Mastery == "in_progress")
            {
                units[current.CurrentUnitIndex] = prev with { Mastery = "not_started" };
            }
        }

        units[targetIndex] = units[targetIndex] with { Mastery = "in_progress" };
        return current with
        {
            Phase = "learning",
            Units = units,
            CurrentUnitIndex = targetIndex,
            CurrentAction = "explain",
            LastQuestion = null
        };
    }

    public static StudyStateDto RecordWeakPoints(StudyStateDto current, string? gaps, string nextAction)
    {
        var units = current.Units.ToList();
        if (current.CurrentUnitIndex >= 0 && current.CurrentUnitIndex < units.Count && !string.IsNullOrWhiteSpace(gaps))
        {
            var existing = units[current.CurrentUnitIndex];
            var merged = string.IsNullOrWhiteSpace(existing.WeakPoints)
                ? gaps.Trim()
                : $"{existing.WeakPoints}；{gaps.Trim()}";
            units[current.CurrentUnitIndex] = existing with { WeakPoints = merged.Length <= 400 ? merged : merged[..400] };
        }

        return current with
        {
            Units = units,
            CurrentAction = nextAction
        };
    }

    private static int FindNextPendingUnitIndex(List<StudyUnitDto> units, int startFrom)
    {
        for (var i = Math.Max(0, startFrom); i < units.Count; i++)
        {
            if (units[i].Mastery is "not_started" or "in_progress") return i;
        }

        for (var i = 0; i < Math.Min(startFrom, units.Count); i++)
        {
            if (units[i].Mastery is "not_started" or "in_progress") return i;
        }

        return -1;
    }
}
