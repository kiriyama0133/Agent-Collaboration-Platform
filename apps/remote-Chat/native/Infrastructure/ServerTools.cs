using System.ComponentModel;
using System.Globalization;
using System.Text;
using Maf.Chat.Application;
using Microsoft.Extensions.AI;

namespace Maf.Chat.Infrastructure;

public sealed class GetCurrentTimeTool : IServerTool
{
    public GetCurrentTimeTool()
    {
        Definition = AIFunctionFactory.Create(typeof(GetCurrentTimeTool).GetMethod(nameof(GetCurrentTime))!, this);
    }

    public AITool Definition { get; }
    public bool IsAvailable => true;

    [Description("Get the current date and time.")]
    public string GetCurrentTime(
        [Description("Optional IANA time zone id such as Asia/Shanghai.")] string? timeZone = null)
    {
        var now = DateTimeOffset.Now;
        if (!string.IsNullOrWhiteSpace(timeZone))
        {
            try
            {
                now = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(timeZone));
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return $"Unknown time zone '{timeZone}'. Local time is {Format(now)}.";
            }
        }

        return Format(now);
    }

    private static string Format(DateTimeOffset value)
        => value.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
}

public sealed class WebSearchTool : IServerTool
{
    private const int MaxQueryChars = 128;
    private const int MaxCharsPerHit = 800;
    private const int MaxHits = 10;

    private readonly HttpSearchClient _client;
    private readonly ISearchSettings _settings;

    public WebSearchTool(HttpSearchClient client, ISearchSettings settings)
    {
        _client = client;
        _settings = settings;
        Definition = AIFunctionFactory.Create(typeof(WebSearchTool).GetMethod(nameof(Search))!, this);
    }

    public AITool Definition { get; }
    public bool IsAvailable => _settings.IsUsable;

    [Description("Search the live web for current facts, news, or recent releases.")]
    public async Task<string> Search(
        [Description("Short search keywords in the user's language.")] string query,
        [Description("Number of results (1-10).")] int? count = null,
        CancellationToken cancellationToken = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "搜索词为空，请提供具体关键词。";
        if (trimmed.Length > MaxQueryChars) trimmed = trimmed[..MaxQueryChars];

        var limit = Math.Clamp(count ?? _settings.Current.MaxResults, 1, MaxHits);
        var hits = await _client.SearchAsync(trimmed, limit, cancellationToken);
        if (hits.Count == 0) return $"没有找到与「{trimmed}」相关的结果。";

        var sb = new StringBuilder();
        for (var i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            sb.Append('[').Append(i + 1).Append("] ").AppendLine(hit.Title);
            sb.AppendLine(hit.Url);
            var meta = string.Join(" · ", new[] { hit.Site, hit.Published }.Where(v => !string.IsNullOrEmpty(v)));
            if (meta.Length > 0) sb.AppendLine(meta);
            sb.AppendLine(hit.Text.Length <= MaxCharsPerHit ? hit.Text : $"{hit.Text[..MaxCharsPerHit]}…");
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }
}
