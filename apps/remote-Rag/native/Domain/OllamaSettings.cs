using Maf.Rag.Contracts;

namespace Maf.Rag.Domain;

internal static class OllamaSettings
{
    public const string DefaultBaseUrl = "http://127.0.0.1:11434";

    public static OllamaConfig Default() => new(
        Enabled: true,
        BaseUrl: DefaultBaseUrl,
        HeartbeatIntervalSeconds: 15,
        EmbeddingModel: string.Empty,
        EmbeddingDimensions: null);

    public static OllamaConfig Normalize(OllamaConfig? raw)
    {
        var def = Default();
        if (raw is null) return def;

        var url = CleanBaseUrl(raw.BaseUrl);
        var heartbeat = raw.HeartbeatIntervalSeconds <= 0
            ? 0
            : Math.Clamp(raw.HeartbeatIntervalSeconds, 5, 300);
        var model = raw.EmbeddingModel?.Trim() ?? string.Empty;
        var dims = raw.EmbeddingDimensions is > 0 and <= 16384 ? raw.EmbeddingDimensions : null;

        return new OllamaConfig(raw.Enabled, url, heartbeat, model, dims);
    }

    public static string CleanBaseUrl(string? baseUrl)
    {
        var trimmed = baseUrl?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) return DefaultBaseUrl;
        var bounded = trimmed.Length <= 256 ? trimmed : trimmed[..256];
        return bounded.TrimEnd('/');
    }

    public static bool IsLikelyEmbeddingModel(string name, string? family) =>
        name.Contains("embed", StringComparison.OrdinalIgnoreCase)
        || name.Contains("bge", StringComparison.OrdinalIgnoreCase)
        || name.Contains("minilm", StringComparison.OrdinalIgnoreCase)
        || name.Contains("e5-", StringComparison.OrdinalIgnoreCase)
        || (family?.Contains("bert", StringComparison.OrdinalIgnoreCase) ?? false);

    public static OllamaConnectionStatus MakeStatus(
        OllamaConfig config,
        string state,
        string? version = null,
        long? latencyMs = null,
        string? error = null) => new(
            State: state,
            BaseUrl: config.BaseUrl,
            Version: version,
            EmbeddingModel: string.IsNullOrEmpty(config.EmbeddingModel) ? null : config.EmbeddingModel,
            EmbeddingDimensions: config.EmbeddingDimensions,
            LatencyMs: latencyMs,
            Error: error,
            CheckedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
}
