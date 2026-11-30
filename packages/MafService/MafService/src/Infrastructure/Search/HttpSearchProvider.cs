using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MafService.Application.Exceptions;
using MafService.Application.Search;
using MafService.Contracts.Search;

namespace MafService.Infrastructure.Search;

// 两家服务商的请求/鉴权/错误处理完全一致，差异只在 URL 和字段名，公共部分放这里
internal abstract class HttpSearchProvider(HttpClient http, SearchProviderConfig config) : ISearchProvider
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    protected abstract string DefaultEndpoint { get; }

    public abstract Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default);

    protected async Task<JsonDocument> PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        var endpoint = config.Endpoint.Length > 0 ? config.Endpoint : DefaultEndpoint;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint.TrimEnd('/')}{path}")
        {
            Content = JsonContent.Create(body, options: WireOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new SearchProviderException(Describe(response.StatusCode, payload));
        }

        return JsonDocument.Parse(payload);
    }

    protected static string Text(JsonElement item, string name)
        => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    protected static string First(string primary, string fallback)
        => primary.Length > 0 ? primary : fallback;

    protected static string? Optional(string value)
        => value.Length > 0 ? value : null;

    private static string Describe(HttpStatusCode status, string payload) => (int)status switch
    {
        401 or 403 => "搜索服务拒绝访问：API Key 无效或没有权限",
        402 => "搜索服务账户余额不足，请到服务商控制台充值",
        429 => "搜索服务请求过于频繁，请稍后再试",
        400 => $"搜索服务拒绝了请求：{Excerpt(payload)}",
        _ => $"搜索服务暂时不可用（HTTP {(int)status}）"
    };

    // 只在 400 时回显，用于定位请求字段问题；其余状态码的响应体可能很大且不可信
    private static string Excerpt(string payload)
    {
        var text = payload.Length > 200 ? payload[..200] : payload;
        return text.Replace('\r', ' ').Replace('\n', ' ');
    }
}
