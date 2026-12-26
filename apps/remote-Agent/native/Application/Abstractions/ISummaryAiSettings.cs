namespace Maf.Agent.Application;

/// <summary>摘要模型模式常量。</summary>
public static class SummaryModelModes
{
    public const string FollowPrimary = "follow_primary";
    public const string Custom = "custom";

    public static string Normalize(string? raw)
        => string.Equals(raw?.Trim(), Custom, StringComparison.OrdinalIgnoreCase)
            ? Custom
            : FollowPrimary;
}

/// <summary>独立摘要模型配置（遵循与主模型一致的凭据隔离规则，绝不向前端回传 ApiKey）。</summary>
public sealed record SummaryAiConfig(
    string Mode,
    string Endpoint,
    string ApiKey,
    string ModelId,
    TimeSpan? NetworkTimeout = null)
{
    public bool IsCustom => string.Equals(Mode, SummaryModelModes.Custom, StringComparison.OrdinalIgnoreCase);

    public bool HasCustomCredentials
        => !string.IsNullOrWhiteSpace(Endpoint)
           && !string.IsNullOrWhiteSpace(ApiKey)
           && !string.IsNullOrWhiteSpace(ModelId);
}

public interface ISummaryAiSettings
{
    SummaryAiConfig Current { get; }

    SummaryAiConfig Update(
        string? mode,
        string? endpoint,
        string? apiKey,
        string? modelId,
        TimeSpan? timeout);
}
