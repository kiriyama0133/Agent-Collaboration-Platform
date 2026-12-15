using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Maf.Chat.Application;
using Maf.Chat.Domain;

namespace Maf.Chat.Infrastructure;

public sealed class SearchSettings : ISearchSettings
{
    private const string SettingKey = "search";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConversationStore? _store;
    private readonly Lock _lock = new();
    private SearchConfig _current = new(SearchConfig.DeepSeek, string.Empty);

    public SearchSettings(IConversationStore? store = null)
    {
        _store = store;
        var raw = store?.ReadSetting(SettingKey);
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var dto = JsonSerializer.Deserialize<SearchConfig>(raw, JsonOptions);
                if (dto is not null && SearchConfig.IsKnown(dto.ProviderId))
                {
                    _current = dto;
                }
            }
            catch (JsonException)
            {
            }
        }
    }

    public SearchConfig Current
    {
        get
        {
            lock (_lock) return _current;
        }
    }

    public bool IsUsable
    {
        get
        {
            var current = Current;
            return SearchConfig.IsKnown(current.ProviderId) && !string.IsNullOrWhiteSpace(current.ApiKey);
        }
    }

    public SearchConfig Update(string? providerId, string? apiKey, string? endpoint, int maxResults)
    {
        var cleanProvider = providerId?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!SearchConfig.IsKnown(cleanProvider))
        {
            throw new InputValidationException($"不支持的搜索服务商：{providerId}");
        }
        if (maxResults is < 1 or > 50)
        {
            throw new InputValidationException("搜索结果条数需在 1 到 50 之间");
        }

        var cleanEndpoint = string.IsNullOrWhiteSpace(endpoint)
            ? string.Empty
            : AiSettings.ValidateHttpUrl(endpoint, "搜索服务地址");

        var incomingKey = apiKey?.Trim() ?? string.Empty;

        lock (_lock)
        {
            var sameProvider = string.Equals(_current.ProviderId, cleanProvider, StringComparison.OrdinalIgnoreCase);
            var sameEndpoint = string.Equals(_current.Endpoint, cleanEndpoint, StringComparison.OrdinalIgnoreCase);

            // 防止 SSRF 窃取内存中的 Bearer Key：一旦变更服务商或 Endpoint，必须重新提供 ApiKey
            var resolvedKey = incomingKey.Length > 0
                ? incomingKey
                : (sameProvider && sameEndpoint ? _current.ApiKey : string.Empty);

            if (string.IsNullOrWhiteSpace(resolvedKey))
            {
                throw !sameEndpoint && sameProvider && !string.IsNullOrWhiteSpace(_current.ApiKey)
                    ? new InputValidationException("修改搜索服务地址时必须重新填写 API Key")
                    : new SearchNotConfiguredException("尚未配置搜索服务的 API Key，请在设置 → 搜索中填写后再试");
            }

            _current = new SearchConfig(cleanProvider, resolvedKey, cleanEndpoint, maxResults);
            _store?.WriteSetting(SettingKey, JsonSerializer.Serialize(_current, JsonOptions));
            return _current;
        }
    }
}

public sealed class HttpSearchClient(ISearchSettings settings)
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);
    private static readonly HttpClient SharedHttp = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int maxResults, CancellationToken cancellationToken = default)
    {
        var config = settings.Current;
        if (!SearchConfig.IsKnown(config.ProviderId) || string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new SearchNotConfiguredException("尚未配置搜索服务的 API Key");
        }

        return config.ProviderId.Equals(SearchConfig.Bocha, StringComparison.OrdinalIgnoreCase)
            ? await SearchBochaAsync(config, query, maxResults, cancellationToken)
            : await SearchDeepSeekAsync(config, query, maxResults, cancellationToken);
    }

    private static async Task<IReadOnlyList<SearchHit>> SearchDeepSeekAsync(
        SearchConfig config,
        string query,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Endpoint.Length > 0 ? config.Endpoint : "https://api.deepseek.com/v1";
        using var doc = await PostAsync($"{baseUrl}/tools/search", config.ApiKey, new { query, count = maxResults, need_content = false }, cancellationToken);

        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var hits = new List<SearchHit>(results.GetArrayLength());
        foreach (var item in results.EnumerateArray())
        {
            var url = ReadText(item, "url");
            if (url.Length == 0) continue;

            hits.Add(new SearchHit(
                ReadText(item, "title"),
                url,
                FirstNonEmpty(ReadText(item, "summary"), ReadText(item, "snippet")),
                NullIfEmpty(ReadText(item, "site_name")),
                NullIfEmpty(ReadText(item, "date"))));
        }

        return hits;
    }

    private static async Task<IReadOnlyList<SearchHit>> SearchBochaAsync(
        SearchConfig config,
        string query,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Endpoint.Length > 0 ? config.Endpoint : "https://api.bochaai.com/v1";
        using var doc = await PostAsync(
            $"{baseUrl}/web-search",
            config.ApiKey,
            new { query, count = maxResults, freshness = "noLimit", summary = true },
            cancellationToken);

        var root = doc.RootElement;
        if (root.TryGetProperty("code", out var code) && code.TryGetInt32(out var codeVal) && codeVal != 200)
        {
            throw new SearchProviderException($"搜索服务返回错误：{ReadText(root, "msg")}");
        }

        if (root.TryGetProperty("data", out var data)) root = data;
        if (!root.TryGetProperty("webPages", out var pages)
            || !pages.TryGetProperty("value", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var hits = new List<SearchHit>(items.GetArrayLength());
        foreach (var item in items.EnumerateArray())
        {
            var url = ReadText(item, "url");
            if (url.Length == 0) continue;

            hits.Add(new SearchHit(
                ReadText(item, "name"),
                url,
                FirstNonEmpty(ReadText(item, "summary"), ReadText(item, "snippet")),
                NullIfEmpty(ReadText(item, "siteName")),
                NullIfEmpty(ReadText(item, "datePublished"))));
        }

        return hits;
    }

    private static async Task<JsonDocument> PostAsync(string url, string apiKey, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body, options: WireOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await SharedHttp.SendAsync(request, cancellationToken);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new SearchProviderException(DescribeHttpError(response.StatusCode, payload));
        }

        return JsonDocument.Parse(payload);
    }

    private static string DescribeHttpError(HttpStatusCode status, string payload) => (int)status switch
    {
        401 or 403 => "搜索服务拒绝访问：API Key 无效或无权限",
        402 => "搜索服务账户余额不足",
        429 => "搜索服务请求过于频繁，请稍后再试",
        400 => $"搜索服务拒绝了请求：{(payload.Length > 200 ? payload[..200] : payload).Replace('\r', ' ').Replace('\n', ' ')}",
        _ => $"搜索服务暂时不可用（HTTP {(int)status}）"
    };

    private static string ReadText(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String ? val.GetString() ?? string.Empty : string.Empty;

    private static string FirstNonEmpty(string a, string b) => a.Length > 0 ? a : b;
    private static string? NullIfEmpty(string s) => s.Length > 0 ? s : null;
}
