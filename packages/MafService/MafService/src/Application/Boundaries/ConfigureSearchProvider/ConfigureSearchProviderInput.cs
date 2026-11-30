using MafService.Application.Exceptions;
using MafService.Application.Interfaces;
using MafService.Contracts.Search;

namespace MafService.Application.Boundaries.ConfigureSearchProvider;

public sealed class ConfigureSearchProviderInput : IInputType
{
    public string ProviderId { get; }
    public string ApiKey { get; }
    public string Endpoint { get; }
    public int MaxResults { get; }

    // ApiKey 允许为空：换服务商之外的其他字段时不必让用户重填，由用例决定能否沿用旧 Key
    public ConfigureSearchProviderInput(string? providerId, string? apiKey, string? endpoint, int maxResults)
    {
        if (!SearchProviderConfig.IsKnown(providerId))
        {
            throw new InputValidationException($"不支持的搜索服务商：{providerId}");
        }

        if (maxResults is < 1 or > 50)
        {
            throw new InputValidationException("搜索结果条数需在 1 到 50 之间");
        }

        var trimmedEndpoint = endpoint?.Trim() ?? string.Empty;
        if (trimmedEndpoint.Length > 0 && !Uri.TryCreate(trimmedEndpoint, UriKind.Absolute, out _))
        {
            throw new InputValidationException("搜索服务地址不是合法的 URL");
        }

        ProviderId = providerId!.Trim().ToLowerInvariant();
        ApiKey = apiKey?.Trim() ?? string.Empty;
        Endpoint = trimmedEndpoint;
        MaxResults = maxResults;
    }
}
