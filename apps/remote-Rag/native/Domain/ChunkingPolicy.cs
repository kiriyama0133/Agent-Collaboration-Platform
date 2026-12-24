using Maf.Rag.Contracts;

namespace Maf.Rag.Domain;

internal static class ChunkingPolicy
{
    private static readonly HashSet<string> ValidTokenizers = new(StringComparer.OrdinalIgnoreCase)
    {
        "cl100k_base", "o200k_base", "char", "heuristic"
    };

    private static readonly string[] DefaultSeparators = ["\n\n", "\n", "。", "！", "？", ". ", " ", ""];

    public static ChunkingConfig Default() => new(
        ChunkSize: 512,
        ChunkOverlap: 64,
        Separators: DefaultSeparators,
        Tokenizer: "cl100k_base");

    public static ChunkingConfig Normalize(ChunkingConfig? raw)
    {
        var def = Default();
        if (raw is null) return def;

        var size = Math.Clamp(raw.ChunkSize, 64, 8192);
        var overlap = Math.Clamp(raw.ChunkOverlap, 0, Math.Max(0, size - 1));
        var seps = raw.Separators is { Length: > 0 } ? raw.Separators : DefaultSeparators;
        var tokenizer = !string.IsNullOrWhiteSpace(raw.Tokenizer) && ValidTokenizers.Contains(raw.Tokenizer.Trim())
            ? raw.Tokenizer.Trim().ToLowerInvariant()
            : def.Tokenizer;

        return new ChunkingConfig(size, overlap, seps, tokenizer);
    }
}
