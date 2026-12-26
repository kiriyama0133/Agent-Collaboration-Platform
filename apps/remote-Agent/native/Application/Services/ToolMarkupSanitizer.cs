using System.Text.RegularExpressions;

namespace Maf.Agent.Application.Services;

/// <summary>
/// 纯文本 DSML 泄漏标记清洗器（零外部 SDK 依赖）。
/// </summary>
public static class ToolMarkupSanitizer
{
    private static readonly Regex DsmlBlockRegex = new(
        @"<[\s｜|]*DSML[\s｜|]*(?:function_)?calls\b[^>]*>[\s\S]*?</[\s｜|]*DSML[\s｜|]*(?:function_)?calls\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DsmlTrailingRegex = new(
        @"<[\s｜|]*DSML[\s｜|]*[\s\S]*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DsmlTagRegex = new(
        @"</?[\s｜|]*DSML[\s｜|]*[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>剥离整段文本中的 DSML 泄漏标记。</summary>
    public static string StripLeakedToolMarkup(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var cleaned = DsmlBlockRegex.Replace(text, string.Empty);
        cleaned = DsmlTrailingRegex.Replace(cleaned, string.Empty);
        cleaned = DsmlTagRegex.Replace(cleaned, string.Empty);
        return cleaned.Trim();
    }

    /// <summary>流式分片专用 DSML 清洗：严禁 Trim 或丢弃纯空白/换行分片。</summary>
    public static string StripLeakedToolMarkupChunk(string? chunk)
    {
        if (string.IsNullOrEmpty(chunk)) return string.Empty;
        if (!chunk.Contains("DSML", StringComparison.OrdinalIgnoreCase)) return chunk;
        var cleaned = DsmlBlockRegex.Replace(chunk, string.Empty);
        cleaned = DsmlTrailingRegex.Replace(cleaned, string.Empty);
        cleaned = DsmlTagRegex.Replace(cleaned, string.Empty);
        return cleaned;
    }
}
