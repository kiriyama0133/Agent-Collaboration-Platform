using System.Text;
using System.Text.RegularExpressions;
using Maf.Rag.Application.Ports;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.Parsers;

/// <summary>
/// Markdown 解析器：自动剥离 YAML Frontmatter、识别标题层级（跳过代码块内的 #），
/// 为每个分段生成章节路径 HeadingPath（如 "架构设计 > 收件箱模式"）。
/// </summary>
internal sealed class MarkdownDocumentParser : IDocumentParser
{
    private static readonly Regex HeadingRegex = new(@"^(#{1,6})\s+(.+?)\s*#*$", RegexOptions.Compiled);
    private static readonly Regex TitleFieldRegex = new(@"^title\s*:\s*[""']?(.+?)[""']?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public bool CanParse(string format) =>
        string.Equals(format, "MD", StringComparison.OrdinalIgnoreCase)
        || string.Equals(format, "MARKDOWN", StringComparison.OrdinalIgnoreCase);

    public ParsedDocument Parse(string fileName, string content)
    {
        var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n');
        var (titleFromFm, body) = StripFrontmatter(normalized);
        var title = !string.IsNullOrWhiteSpace(titleFromFm)
            ? titleFromFm
            : Path.GetFileNameWithoutExtension(fileName);

        var sections = new List<ParsedDocumentSection>();
        var headingStack = new List<(int Level, string Text)>();
        var buffer = new StringBuilder();
        var inCodeFence = false;

        void Flush()
        {
            var text = buffer.ToString().Trim();
            buffer.Clear();
            if (string.IsNullOrEmpty(text)) return;

            var path = headingStack.Count > 0
                ? string.Join(" > ", headingStack.Select(h => h.Text))
                : title;
            sections.Add(new ParsedDocumentSection(path, text));
        }

        foreach (var line in body.Split('\n'))
        {
            var trimmedStart = line.TrimStart();
            if (trimmedStart.StartsWith("```", StringComparison.Ordinal) || trimmedStart.StartsWith("~~~", StringComparison.Ordinal))
            {
                inCodeFence = !inCodeFence;
                buffer.AppendLine(line);
                continue;
            }

            if (!inCodeFence)
            {
                var match = HeadingRegex.Match(line);
                if (match.Success)
                {
                    Flush();
                    var level = match.Groups[1].Value.Length;
                    var text = match.Groups[2].Value.Trim();

                    while (headingStack.Count > 0 && headingStack[^1].Level >= level)
                        headingStack.RemoveAt(headingStack.Count - 1);
                    headingStack.Add((level, text));
                    continue;
                }
            }

            buffer.AppendLine(line);
        }

        Flush();

        if (sections.Count == 0 && !string.IsNullOrWhiteSpace(body))
            sections.Add(new ParsedDocumentSection(title, body.Trim()));

        return new ParsedDocument(title, "MD", sections);
    }

    private static (string? Title, string Body) StripFrontmatter(string text)
    {
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
            return (null, text);

        var endIdx = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (endIdx < 0) return (null, text);

        var fmBlock = text[4..endIdx];
        string? title = null;
        foreach (var line in fmBlock.Split('\n'))
        {
            var m = TitleFieldRegex.Match(line.Trim());
            if (m.Success)
            {
                title = m.Groups[1].Value.Trim();
                break;
            }
        }

        return (title, text[(endIdx + 5)..]);
    }
}
