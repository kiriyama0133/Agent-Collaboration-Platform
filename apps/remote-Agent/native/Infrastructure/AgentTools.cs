using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Maf.Agent.Application;
using Maf.Agent.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Agent.Infrastructure;

public sealed partial class ClientToolBroker(ILogger<ClientToolBroker> logger) : IClientToolBroker
{
    private const int MaxTools = 32;
    private const int MaxDescriptionChars = 1024;
    private static readonly TimeSpan InvocationTimeout = TimeSpan.FromSeconds(180);

    private readonly ConcurrentDictionary<string, ConnectionEntry> _connections = new();

    public void Register(string connectionId, string? projectId, IReadOnlyList<ClientToolDeclaration> declarations)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            logger.LogWarning("Ignored client tool registration from {ConnectionId}: missing projectId", connectionId);
            return;
        }

        var cleanProjectId = projectId.Trim();
        var accepted = declarations
            .Where(IsAcceptable)
            .Take(MaxTools)
            .Select(d => new ClientToolDeclaration(d.Name, d.Description.Length <= MaxDescriptionChars ? d.Description : d.Description[..MaxDescriptionChars], d.Parameters))
            .ToList();

        var tools = accepted
            .Select(d => (IClientTool)new ClientToolProxy(this, connectionId, d))
            .ToList();

        _connections.AddOrUpdate(
            connectionId,
            _ => new ConnectionEntry(cleanProjectId, tools),
            (_, existing) =>
            {
                existing.ProjectId = cleanProjectId;
                existing.Tools = tools;
                return existing;
            });
    }

    public void Unregister(string connectionId)
    {
        if (!_connections.TryRemove(connectionId, out var entry)) return;

        foreach (var callId in entry.Pending.Keys)
        {
            if (entry.Pending.TryRemove(callId, out var pending))
            {
                pending.TrySetResult(new ClientToolResult("前端窗口连接已断开，调用中止", true));
            }
        }
    }

    public IReadOnlyList<IAgentTool> Resolve(string connectionId, string? projectId)
        => _connections.TryGetValue(connectionId, out var entry)
           && !string.IsNullOrWhiteSpace(projectId)
           && string.Equals(entry.ProjectId, projectId.Trim(), StringComparison.Ordinal)
            ? entry.Tools
            : [];

    public async Task<ClientToolResult> RequestAsync(
        string connectionId,
        string callId,
        string toolName,
        JsonElement? arguments,
        CancellationToken cancellationToken)
    {
        if (!_connections.TryGetValue(connectionId, out var entry))
        {
            return new ClientToolResult($"前端未连接，工具 {toolName} 不可用", true);
        }

        var pending = new TaskCompletionSource<ClientToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!entry.Pending.TryAdd(callId, pending))
        {
            return new ClientToolResult($"工具调用 {callId} 重复发起", true);
        }

        try
        {
            using var timeout = new CancellationTokenSource(InvocationTimeout);
            await using var timeoutReg = timeout.Token.Register(() =>
                pending.TrySetResult(new ClientToolResult($"工具 {toolName} 执行超时（{InvocationTimeout.TotalSeconds:0}s）", true)));
            await using var abortReg = cancellationToken.Register(() => pending.TrySetCanceled(cancellationToken));

            return await pending.Task;
        }
        finally
        {
            entry.Pending.TryRemove(callId, out _);
        }
    }

    public bool TryComplete(
        string connectionId,
        string callId,
        string result,
        bool failed,
        IReadOnlyList<ChatAttachment>? attachments = null)
    {
        if (!_connections.TryGetValue(connectionId, out var entry) || !entry.Pending.TryRemove(callId, out var pending))
        {
            return false;
        }

        return pending.TrySetResult(new ClientToolResult(result, failed, attachments));
    }

    private static bool IsAcceptable(ClientToolDeclaration d)
        => !string.IsNullOrWhiteSpace(d.Name)
           && ToolNamePattern().IsMatch(d.Name)
           && !string.IsNullOrWhiteSpace(d.Description)
           && d.Parameters.ValueKind == JsonValueKind.Object
           && d.Parameters.TryGetProperty("type", out var type)
           && type.ValueKind == JsonValueKind.String
           && string.Equals(type.GetString(), "object", StringComparison.Ordinal);

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9_-]{0,63}$")]
    private static partial Regex ToolNamePattern();

    private sealed class ConnectionEntry(string projectId, List<IClientTool> tools)
    {
        public ConcurrentDictionary<string, TaskCompletionSource<ClientToolResult>> Pending { get; } = new();
        public string ProjectId { get; set; } = projectId;
        public IReadOnlyList<IClientTool> Tools { get; set; } = tools;
    }
}

internal sealed class ClientToolProxy(IClientToolBroker broker, string connectionId, ClientToolDeclaration declaration) : IClientTool
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    public JsonElement Parameters { get; } = declaration.Parameters;

    public AITool Definition { get; } = AIFunctionFactory.CreateDeclaration(
        declaration.Name,
        declaration.Description,
        declaration.Parameters,
        returnJsonSchema: null);

    public Task<ClientToolResult> InvokeAsync(string callId, IDictionary<string, object?>? arguments, CancellationToken cancellationToken)
    {
        JsonElement? payload = arguments is null || arguments.Count == 0
            ? null
            : JsonSerializer.SerializeToElement(arguments, WireOptions);
        return broker.RequestAsync(connectionId, callId, Definition.Name, payload, cancellationToken);
    }
}

public sealed class GetCurrentTimeTool : IAgentTool
{
    public GetCurrentTimeTool()
    {
        Definition = AIFunctionFactory.Create(typeof(GetCurrentTimeTool).GetMethod(nameof(GetCurrentTime))!, this);
    }

    public AITool Definition { get; }

    [Description("Get the current date and time.")]
    public string GetCurrentTime([Description("Optional IANA time zone id.")] string? timeZone = null)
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

public sealed class WebSearchTool : IAgentTool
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

    [Description("Search the live web for current facts, documentation, or releases.")]
    public async Task<string> Search(
        [Description("Short search keywords.")] string query,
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
