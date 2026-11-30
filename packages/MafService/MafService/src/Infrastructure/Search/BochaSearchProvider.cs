using System.Text.Json;
using MafService.Application.Exceptions;
using MafService.Application.Search;
using MafService.Contracts.Search;

namespace MafService.Infrastructure.Search;

// POST {endpoint}/web-search → { code, msg, data: { webPages: { value: [ { name, url, snippet, summary, siteName, datePublished } ] } } }
// 博查业务失败也走 HTTP 200，靠 code 判断，所以不能只看状态码
internal sealed class BochaSearchProvider(HttpClient http, SearchProviderConfig config)
    : HttpSearchProvider(http, config)
{
    protected override string DefaultEndpoint => "https://api.bochaai.com/v1";

    public override async Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        using var document = await PostAsync(
            "/web-search",
            new { query, count = maxResults, freshness = "noLimit", summary = true },
            cancellationToken);

        var root = document.RootElement;

        if (root.TryGetProperty("code", out var code) && code.TryGetInt32(out var value) && value != 200)
        {
            throw new SearchProviderException($"搜索服务返回错误：{Text(root, "msg")}");
        }

        // 官方把结果放在 data 下，部分网关会去掉这层
        if (root.TryGetProperty("data", out var data))
        {
            root = data;
        }

        if (!root.TryGetProperty("webPages", out var pages)
            || !pages.TryGetProperty("value", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var hits = new List<SearchHit>(items.GetArrayLength());
        foreach (var item in items.EnumerateArray())
        {
            var url = Text(item, "url");
            if (url.Length == 0)
            {
                continue;
            }

            hits.Add(new SearchHit(
                Text(item, "name"),
                url,
                First(Text(item, "summary"), Text(item, "snippet")),
                Optional(Text(item, "siteName")),
                Optional(Text(item, "datePublished"))));
        }

        return hits;
    }
}
