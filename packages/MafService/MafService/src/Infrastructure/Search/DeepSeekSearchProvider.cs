using System.Text.Json;
using MafService.Application.Search;
using MafService.Contracts.Search;

namespace MafService.Infrastructure.Search;

// POST {endpoint}/tools/search → { results: [ { title, url, snippet, summary, site_name, date } ] }
// summary 是引擎生成的一句话概述，比 snippet 片段更适合回答；正文（content）不取，留给后续的读页面工具
internal sealed class DeepSeekSearchProvider(HttpClient http, SearchProviderConfig config)
    : HttpSearchProvider(http, config)
{
    protected override string DefaultEndpoint => "https://api.deepseek.com/v1";

    public override async Task<IReadOnlyList<SearchHit>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        using var document = await PostAsync(
            "/tools/search",
            new { query, count = maxResults, need_content = false },
            cancellationToken);

        if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var hits = new List<SearchHit>(results.GetArrayLength());
        foreach (var item in results.EnumerateArray())
        {
            var url = Text(item, "url");
            if (url.Length == 0)
            {
                continue;
            }

            hits.Add(new SearchHit(
                Text(item, "title"),
                url,
                First(Text(item, "summary"), Text(item, "snippet")),
                Optional(Text(item, "site_name")),
                Optional(Text(item, "date"))));
        }

        return hits;
    }
}
