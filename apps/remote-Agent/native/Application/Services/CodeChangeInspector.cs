using System.Text.Json;

namespace Maf.Agent.Application.Services;

/// <summary>本回合代码/文件写操作检测结果。</summary>
public sealed record CodeChangeSummary(
    bool HasCodeChanges,
    IReadOnlyList<string> ModifiedFiles,
    IReadOnlyList<string> WriteToolsUsed);

/// <summary>
/// 纯业务规则检测器：基于回合执行轨迹 (<see cref="ChatTraceStep"/>) 判断是否发生过成功的代码/文件写操作，
/// 并提取被修改的文件路径列表，供跨 Workflow 共享审视执行器作为触发门控与上下文输入。
/// </summary>
public static class CodeChangeInspector
{
    private static readonly string[] PathPropertyNames =
    [
        "path",
        "filePath",
        "file_path",
        "targetPath",
        "target_path",
        "newPath",
        "new_path",
        "destination",
        "file"
    ];

    public static CodeChangeSummary Inspect(IReadOnlyList<ChatTraceStep> steps)
    {
        if (steps.Count == 0)
        {
            return new CodeChangeSummary(false, [], []);
        }

        var modifiedFiles = new List<string>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var writeTools = new List<string>();
        var seenTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var step in steps)
        {
            if (!string.Equals(step.Kind, "tool", StringComparison.OrdinalIgnoreCase)) continue;
            if (step.Failed) continue;
            if (string.IsNullOrWhiteSpace(step.ToolName)) continue;
            if (!IsCodeWriteToolName(step.ToolName)) continue;

            if (seenTools.Add(step.ToolName))
            {
                writeTools.Add(step.ToolName);
            }

            if (step.Args is { ValueKind: JsonValueKind.Object } argsObj)
            {
                foreach (var path in ExtractPaths(argsObj))
                {
                    if (seenFiles.Add(path))
                    {
                        modifiedFiles.Add(path);
                    }
                }
            }
        }

        return new CodeChangeSummary(
            HasCodeChanges: writeTools.Count > 0,
            ModifiedFiles: modifiedFiles,
            WriteToolsUsed: writeTools);
    }

    public static bool IsCodeWriteToolName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var lower = name.Trim().ToLowerInvariant();

        // 明确排除只读查询/检索工具
        if (lower.StartsWith("read_", StringComparison.Ordinal)
            || lower.StartsWith("get_", StringComparison.Ordinal)
            || lower.StartsWith("list_", StringComparison.Ordinal)
            || lower.StartsWith("search_", StringComparison.Ordinal)
            || lower.StartsWith("find_", StringComparison.Ordinal)
            || lower.StartsWith("rag_", StringComparison.Ordinal)
            || lower is "open_file" or "web_search" or "get_current_time")
        {
            return false;
        }

        return lower.Contains("write")
            || lower.Contains("edit")
            || lower.Contains("patch")
            || lower.Contains("replace")
            || lower.Contains("apply_diff")
            || lower.Contains("create_file")
            || lower.Contains("create_dir")
            || lower.Contains("delete_entry")
            || lower.Contains("delete_file")
            || lower.Contains("rename_entry")
            || lower.Contains("move_entry");
    }

    private static IEnumerable<string> ExtractPaths(JsonElement argsObj)
    {
        foreach (var prop in argsObj.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.String) continue;
            if (!PathPropertyNames.Any(k => string.Equals(prop.Name, k, StringComparison.OrdinalIgnoreCase))) continue;

            var value = prop.Value.GetString()?.Trim();
            if (!string.IsNullOrWhiteSpace(value))
            {
                yield return value;
            }
        }
    }
}
