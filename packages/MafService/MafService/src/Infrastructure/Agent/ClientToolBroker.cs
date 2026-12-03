using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using MafService.Application.Agent;
using MafService.Application.Boundaries.Conversations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace MafService.Infrastructure.Agent;

/// <summary>
/// 按连接维护前端工具声明，并把模型的一次 tool_call 变成「推给前端 + 等回填」。
/// 单例：Hub 每个方法调用都会新建 Hub 实例，状态不能挂在 Hub 上。
/// </summary>
public sealed partial class ClientToolBroker(ILogger<ClientToolBroker> logger) : IClientToolBroker
{
    private const int MaxTools = 16;
    private const int MaxDescriptionChars = 1024;

    // 前端跑的是本地文件操作，正常都是毫秒级；但命令类工具（run_command / run_ssh）本来就要跑几十秒，
    // 所以这个等待上限必须高于 fs-node 那边的命令超时（120s），否则命令还在跑就已经被判定失败了
    private static readonly TimeSpan InvocationTimeout = TimeSpan.FromSeconds(180);

    private readonly ConcurrentDictionary<string, ConnectionEntry> _connections = new();
    private readonly ILogger<ClientToolBroker> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public void Register(string connectionId, string? agentId, IReadOnlyList<ClientToolDeclaration> declarations)
    {
        // 没有归属的工具声明等于可以注入任何会话，宁可不收
        if (string.IsNullOrWhiteSpace(agentId))
        {
            _logger.LogWarning("Ignored client tool registration from {ConnectionId}: missing agent id", connectionId);
            return;
        }

        var accepted = declarations
            .Where(IsAcceptable)
            .Take(MaxTools)
            .Select(declaration => new ClientToolDeclaration(
                declaration.Name,
                Clip(declaration.Description, MaxDescriptionChars),
                declaration.Parameters))
            .ToList();

        var tools = accepted
            .Select(declaration => (IClientTool)new ClientToolProxy(this, connectionId, declaration))
            .ToList();

        // 保留原有 entry 里的 pending：注册可能发生在已有调用等待回填的时候
        _connections.AddOrUpdate(
            connectionId,
            _ => new ConnectionEntry(agentId, tools),
            (_, existing) =>
            {
                existing.AgentId = agentId;
                existing.Tools = tools;
                return existing;
            });

        _logger.LogInformation(
            "Client tools registered for {ConnectionId} ({AgentId}): {Tools}",
            connectionId,
            agentId,
            string.Join(", ", accepted.Select(t => t.Name)));
    }

    public void Unregister(string connectionId)
    {
        if (!_connections.TryRemove(connectionId, out var entry))
        {
            return;
        }

        foreach (var callId in entry.Pending.Keys)
        {
            if (entry.Pending.TryRemove(callId, out var pending))
            {
                pending.TrySetResult(new ClientToolResult("前端连接已断开，本次调用未执行", true));
            }
        }

        _logger.LogInformation("Client tools unregistered for {ConnectionId}", connectionId);
    }

    public IReadOnlyList<IChatTool> Resolve(string connectionId, string? agentId)
        => _connections.TryGetValue(connectionId, out var entry)
           && !string.IsNullOrEmpty(agentId)
           && string.Equals(entry.AgentId, agentId, StringComparison.Ordinal)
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
            return new ClientToolResult($"前端未连接，工具 {toolName} 不存在", true);
        }

        var pending = new TaskCompletionSource<ClientToolResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        // 同一个 callId 重复进入说明上游重试了；直接放回旧结果会串号，让后来的这次失败更诚实
        if (!entry.Pending.TryAdd(callId, pending))
        {
            return new ClientToolResult($"工具调用 {callId} 正在等待结果，重复发起", true);
        }

        try
        {
            using var timeout = new CancellationTokenSource(InvocationTimeout);
            await using var timeoutRegistration = timeout.Token.Register(() =>
                pending.TrySetResult(new ClientToolResult($"工具 {toolName} 执行超时（{InvocationTimeout.TotalSeconds:0}s）", true)));
            await using var abortRegistration = cancellationToken.Register(() => pending.TrySetCanceled(cancellationToken));

            _logger.LogDebug(
                "Dispatching client tool {ToolName} ({CallId}) to {ConnectionId} with {Args}",
                toolName,
                callId,
                connectionId,
                arguments?.GetRawText() ?? "{}");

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
        if (!_connections.TryGetValue(connectionId, out var entry)
            || !entry.Pending.TryRemove(callId, out var pending))
        {
            return false;
        }

        return pending.TrySetResult(new ClientToolResult(result, failed, attachments));
    }

    // 声明进的是 prompt，等于让客户端往模型上下文里写东西：只收形状合规的，超限的整条丢弃
    private static bool IsAcceptable(ClientToolDeclaration declaration)
        => !string.IsNullOrWhiteSpace(declaration.Name)
           && ToolNamePattern().IsMatch(declaration.Name)
           && !string.IsNullOrWhiteSpace(declaration.Description)
           && IsObjectSchema(declaration.Parameters);

    // 光看 ValueKind 不够：{"type":"string"} 本身也是个 JSON object，但模型的参数 schema 必须是 object
    private static bool IsObjectSchema(JsonElement schema)
        => schema.ValueKind == JsonValueKind.Object
           && schema.TryGetProperty("type", out var type)
           && type.ValueKind == JsonValueKind.String
           && string.Equals(type.GetString(), "object", StringComparison.Ordinal);

    private static string Clip(string value, int max)
        => value.Length <= max ? value : value[..max];

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9_-]{0,63}$")]
    private static partial Regex ToolNamePattern();

    private sealed class ConnectionEntry(string agentId, List<IClientTool> tools)
    {
        public ConcurrentDictionary<string, TaskCompletionSource<ClientToolResult>> Pending { get; } = new();

        /// <summary>上报工具时声明的归属，必须与会话 AgentId 一致才会被解析出来</summary>
        public string AgentId { get; set; } = agentId;

        public IReadOnlyList<IClientTool> Tools { get; set; } = tools;
    }
}
