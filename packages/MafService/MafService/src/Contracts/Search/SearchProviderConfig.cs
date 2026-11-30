namespace MafService.Contracts.Search;

// 当前生效的搜索服务配置：ApiKey 只活在进程内存里，不落库、不回传前端
public sealed class SearchProviderConfig
{
    public const string DeepSeek = "deepseek";
    public const string Bocha = "bocha";

    public required string ProviderId { get; init; }
    public required string ApiKey { get; init; }

    // 空表示用服务商默认地址，非空时必须能解析成绝对 URL
    public string Endpoint { get; init; } = string.Empty;

    public int MaxResults { get; init; } = 5;

    public static bool IsKnown(string? providerId)
        => string.Equals(providerId, DeepSeek, StringComparison.OrdinalIgnoreCase)
           || string.Equals(providerId, Bocha, StringComparison.OrdinalIgnoreCase);
}
