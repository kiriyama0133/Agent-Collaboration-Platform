using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using MafService.Application.Agent;
using MafService.Application.Search;
using MafService.Application.Services;
using MafService.Infrastructure.Search;
using Microsoft.Extensions.AI;

namespace MafService.Infrastructure.Agent;

// 联网搜索工具。服务商由设置决定，工具只负责裁剪与排版：
// 结果会作为 tool 消息进上下文，单条硬截断，宁可少给也不让一次搜索吃掉几万 token
// 方法名就是模型看到的工具名，不能改成 SearchAsync
[SuppressMessage("Roslynator", "RCS1046:Add suffix 'Async' to asynchronous method name", Justification = "The method name is the tool name exposed to the model.")]
public sealed class WebSearchTool : IChatTool
{
    // DeepSeek 的 query 上限是 128 个 Unicode 字符，超了直接 400
    private const int MaxQueryChars = 128;
    private const int MaxCharsPerHit = 800;
    private const int MaxHits = 10;

    private readonly ISearchProviderFactory _providerFactory;
    private readonly ISearchProviderSettings _settings;

    public WebSearchTool(ISearchProviderFactory providerFactory, ISearchProviderSettings settings)
    {
        _providerFactory = providerFactory ?? throw new ArgumentNullException(nameof(providerFactory));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        Definition = AIFunctionFactory.Create(typeof(WebSearchTool).GetMethod(nameof(Search))!, this);
    }

    public AIFunction Definition { get; }

    public bool IsAvailable => SearchProviderGuard.IsUsable(_settings.Current);

    [Description("Search the live web for current facts: news, prices, releases, or anything newer than your training data. Returns titles, URLs and short snippets with publish dates.")]
    public async Task<string> Search(
        [Description("Search keywords in the user's language. Short keyword queries beat full sentences. Supports site:, quoted phrases and after:YYYY-MM-DD.")]
        string query,
        [Description("How many results to return, 1-10. Omit to use the configured default.")]
        int? count = null,
        CancellationToken cancellationToken = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "搜索词为空，请提供一个更具体的关键词。";
        }

        if (trimmed.Length > MaxQueryChars)
        {
            trimmed = trimmed[..MaxQueryChars];
        }

        var limit = Math.Clamp(count ?? _settings.Current.MaxResults, 1, MaxHits);
        var hits = await _providerFactory.Create().SearchAsync(trimmed, limit, cancellationToken);

        if (hits.Count == 0)
        {
            return $"没有找到与「{trimmed}」相关的结果。换一个更短的关键词，或去掉限定条件再试。";
        }

        var builder = new StringBuilder();
        for (var index = 0; index < hits.Count; index++)
        {
            var hit = hits[index];
            builder.Append('[').Append(index + 1).Append("] ").AppendLine(hit.Title);
            builder.AppendLine(hit.Url);

            var meta = string.Join(" · ", new[] { hit.Site, hit.Published }.Where(value => !string.IsNullOrEmpty(value)));
            if (meta.Length > 0)
            {
                builder.AppendLine(meta);
            }

            builder.AppendLine(Clip(hit.Text));
            builder.AppendLine();
        }

        return builder.ToString().TrimEnd();
    }

    private static string Clip(string text)
        => text.Length <= MaxCharsPerHit ? text : $"{text[..MaxCharsPerHit]}…";
}
