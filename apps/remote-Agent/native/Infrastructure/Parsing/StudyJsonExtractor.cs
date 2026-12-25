using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层原始文本清洗与 JSON 片段提取器：
/// 从可能混杂 DSML 工具标签、Markdown 围栏或多余解释文字的模型输出中提取合法 JSON 对象边界。
/// </summary>
internal static class StudyJsonExtractor
{
    public static string Sanitize(string? rawText) =>
        AgentMessageFactory.StripLeakedToolMarkup(rawText);

    public static string? ExtractJsonObject(string? rawText)
    {
        var cleaned = Sanitize(rawText);
        if (string.IsNullOrWhiteSpace(cleaned)) return null;

        var start = cleaned.IndexOf('{');
        var end = cleaned.LastIndexOf('}');
        if (start < 0 || end <= start) return null;

        return cleaned[start..(end + 1)];
    }
}
