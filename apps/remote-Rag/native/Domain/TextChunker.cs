using System.Text;
using System.Text.RegularExpressions;
using Maf.Rag.Contracts;

namespace Maf.Rag.Domain;

internal sealed record ParsedDocumentSection(string? HeadingPath, string Content);

internal sealed record ParsedDocument(
    string Title,
    string Format,
    IReadOnlyList<ParsedDocumentSection> Sections);

internal sealed record ChunkDraft(
    int ChunkIndex,
    string? HeadingPath,
    string Content,
    int TokenCount);

/// <summary>
/// 领域切分引擎：根据 ChunkingConfig（chunkSize / chunkOverlap / separators / tokenizer）
/// 与可选策略（standard / long / markdown_heading）将解析后的文档段落切分为向量化块。
/// </summary>
internal static class TextChunker
{
    private static readonly Regex CjkRegex = new(@"[\u4E00-\u9FFF\u3400-\u4DBF\u3000-\u303F\uFF00-\uFFEF]", RegexOptions.Compiled);

    public static int EstimateTokens(string text, string tokenizer)
    {
        if (string.IsNullOrEmpty(text)) return 0;

        if (string.Equals(tokenizer, "char", StringComparison.OrdinalIgnoreCase))
            return text.Length;

        var cjkCount = CjkRegex.Matches(text).Count;
        var nonCjkCount = Math.Max(0, text.Length - cjkCount);

        return tokenizer.ToLowerInvariant() switch
        {
            "o200k_base" => (int)Math.Ceiling(cjkCount * 0.65 + nonCjkCount / 4.2),
            "heuristic" => (int)Math.Ceiling(cjkCount * 0.75 + nonCjkCount / 3.8),
            _ => (int)Math.Ceiling(cjkCount * 0.8 + nonCjkCount / 4.0) // cl100k_base
        };
    }

    public static IReadOnlyList<ChunkDraft> Chunk(
        ParsedDocument doc,
        ChunkingConfig baseConfig,
        string? strategyOverride = null)
    {
        var config = ApplyStrategy(baseConfig, strategyOverride);
        var chunks = new List<ChunkDraft>();
        var idx = 0;

        foreach (var section in doc.Sections)
        {
            var body = section.Content.Trim();
            if (string.IsNullOrEmpty(body)) continue;

            var prefix = string.IsNullOrWhiteSpace(section.HeadingPath)
                ? string.Empty
                : $"[{section.HeadingPath}]\n";
            var prefixTokens = EstimateTokens(prefix, config.Tokenizer);
            var effectiveMax = Math.Max(64, config.ChunkSize - prefixTokens);
            var effectiveOverlap = Math.Min(config.ChunkOverlap, Math.Max(0, effectiveMax / 2));

            var pieces = SplitRecursive(body, config.Separators, effectiveMax, config.Tokenizer);
            var merged = MergeWithOverlap(pieces, effectiveMax, effectiveOverlap, config.Tokenizer);

            foreach (var piece in merged)
            {
                var trimmed = piece.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                var finalContent = prefix.Length > 0 ? $"{prefix}{trimmed}" : trimmed;
                var tokens = EstimateTokens(finalContent, config.Tokenizer);
                chunks.Add(new ChunkDraft(idx++, section.HeadingPath, finalContent, tokens));
            }
        }

        return chunks;
    }

    private static ChunkingConfig ApplyStrategy(ChunkingConfig cfg, string? strategy) =>
        strategy?.ToLowerInvariant() switch
        {
            "long" => cfg with { ChunkSize = Math.Max(cfg.ChunkSize, 1024), ChunkOverlap = Math.Max(cfg.ChunkOverlap, 128) },
            "markdown_heading" => cfg,
            _ => cfg
        };

    private static List<string> SplitRecursive(
        string text,
        string[] separators,
        int maxTokens,
        string tokenizer,
        int sepIndex = 0)
    {
        if (EstimateTokens(text, tokenizer) <= maxTokens || sepIndex >= separators.Length)
            return HardSplitByLength(text, maxTokens, tokenizer);

        var sep = separators[sepIndex];
        if (string.IsNullOrEmpty(sep))
            return HardSplitByLength(text, maxTokens, tokenizer);

        var rawParts = text.Split(sep, StringSplitOptions.RemoveEmptyEntries);
        if (rawParts.Length <= 1)
            return SplitRecursive(text, separators, maxTokens, tokenizer, sepIndex + 1);

        var result = new List<string>();
        foreach (var part in rawParts)
        {
            var trimmed = part.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;

            if (EstimateTokens(trimmed, tokenizer) <= maxTokens)
            {
                result.Add(trimmed);
            }
            else
            {
                result.AddRange(SplitRecursive(trimmed, separators, maxTokens, tokenizer, sepIndex + 1));
            }
        }

        return result;
    }

    private static List<string> MergeWithOverlap(
        List<string> pieces,
        int maxTokens,
        int overlapTokens,
        string tokenizer)
    {
        var merged = new List<string>();
        var current = new List<string>();
        var currentTokens = 0;

        foreach (var piece in pieces)
        {
            var pt = EstimateTokens(piece, tokenizer);
            if (current.Count > 0 && currentTokens + pt > maxTokens)
            {
                merged.Add(string.Join("\n", current));

                // 保留尾部重叠窗口
                var overlapBuf = new List<string>();
                var acc = 0;
                for (var i = current.Count - 1; i >= 0 && acc < overlapTokens; i--)
                {
                    var t = EstimateTokens(current[i], tokenizer);
                    if (acc + t > maxTokens / 2 && overlapBuf.Count > 0) break;
                    overlapBuf.Insert(0, current[i]);
                    acc += t;
                }

                current = overlapBuf;
                currentTokens = acc;
            }

            current.Add(piece);
            currentTokens += pt;
        }

        if (current.Count > 0)
            merged.Add(string.Join("\n", current));

        return merged;
    }

    private static List<string> HardSplitByLength(string text, int maxTokens, string tokenizer)
    {
        if (EstimateTokens(text, tokenizer) <= maxTokens)
            return [text];

        var approxCharsPerChunk = Math.Max(80, maxTokens * 2);
        var list = new List<string>();
        var sb = new StringBuilder();

        for (var i = 0; i < text.Length; i += approxCharsPerChunk)
        {
            sb.Clear();
            var len = Math.Min(approxCharsPerChunk, text.Length - i);
            sb.Append(text, i, len);
            list.Add(sb.ToString());
        }

        return list;
    }
}
