using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Maf.Design.Application;
using Maf.Design.Domain;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Maf.Design.Infrastructure;

public sealed partial class ClientToolBroker(ILogger<ClientToolBroker> logger) : IClientToolBroker
{
    private const int MaxTools = 32;
    private const int MaxDescriptionChars = 1024;
    private static readonly TimeSpan InvocationTimeout = TimeSpan.FromSeconds(180);

    private readonly ConcurrentDictionary<string, ConnectionEntry> _connections = new();

    public void Register(string connectionId, string? canvasId, IReadOnlyList<ClientToolDeclaration> declarations)
    {
        if (string.IsNullOrWhiteSpace(canvasId))
        {
            logger.LogWarning("Ignored design tool registration from {ConnectionId}: missing canvasId", connectionId);
            return;
        }

        var cleanCanvasId = canvasId.Trim();
        var accepted = declarations
            .Where(IsAcceptable)
            .Take(MaxTools)
            .Select(d => new ClientToolDeclaration(d.Name, d.Description.Length <= MaxDescriptionChars ? d.Description : d.Description[..MaxDescriptionChars], d.Parameters))
            .ToList();

        var tools = accepted
            .Select(d => (IClientTool)new ClientToolProxy(this, connectionId, d))
            .ToList();

        var entry = _connections.GetOrAdd(connectionId, static _ => new ConnectionEntry());
        entry.ToolsByCanvas[cleanCanvasId] = tools;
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

    public IReadOnlyList<IClientTool> Resolve(string connectionId, string? canvasId)
        => !string.IsNullOrWhiteSpace(canvasId)
           && _connections.TryGetValue(connectionId, out var entry)
           && entry.ToolsByCanvas.TryGetValue(canvasId.Trim(), out var tools)
            ? tools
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
            return new ClientToolResult($"前端未连接，画布工具 {toolName} 不可用", true);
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
                pending.TrySetResult(new ClientToolResult($"画布工具 {toolName} 执行超时（{InvocationTimeout.TotalSeconds:0}s）", true)));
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

    private sealed class ConnectionEntry
    {
        public ConcurrentDictionary<string, TaskCompletionSource<ClientToolResult>> Pending { get; } = new();
        public ConcurrentDictionary<string, IReadOnlyList<IClientTool>> ToolsByCanvas { get; } = new(StringComparer.Ordinal);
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
