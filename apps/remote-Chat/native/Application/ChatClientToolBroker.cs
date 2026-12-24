using System.Collections.Concurrent;
using System.Text.Json;
using Maf.Chat.Domain;

namespace Maf.Chat.Application;

public sealed record ClientToolDeclaration(string Name, string Description, JsonElement Parameters);

public sealed record ClientToolOutcome(
    string Result,
    bool Failed,
    IReadOnlyList<ChatAttachment>? Attachments = null);

public interface IClientChatTool
{
    string Name { get; }
    string Description { get; }
    JsonElement Parameters { get; }
    Task<ClientToolOutcome> ExecuteAsync(
        string callId,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken);
}

/// <summary>
/// Chat 前端插件工具桥接器：维护每个连接注册的客户端工具声明，并在工具调用时挂起等待前端回传结果。
/// </summary>
internal sealed class ChatClientToolBroker
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<ClientToolDeclaration>> _declarations = new();
    private readonly ConcurrentDictionary<string, PendingCall> _pending = new();

    public void Register(string connectionId, string agentId, IReadOnlyList<ClientToolDeclaration> declarations)
    {
        _declarations[Key(connectionId, agentId)] = declarations;
    }

    public IReadOnlyList<IClientChatTool> ResolveTools(string connectionId, string agentId)
    {
        if (!_declarations.TryGetValue(Key(connectionId, agentId), out var list) || list.Count == 0)
            return [];

        return list.Select(d => (IClientChatTool)new BrokerClientTool(this, connectionId, d)).ToList();
    }

    public bool TryComplete(
        string connectionId,
        string callId,
        string result,
        bool failed,
        IReadOnlyList<ChatAttachment>? attachments)
    {
        if (!_pending.TryRemove(PendingKey(connectionId, callId), out var pending))
            return false;

        return pending.Tcs.TrySetResult(new ClientToolOutcome(result, failed, attachments));
    }

    public void ReleaseConnection(string connectionId)
    {
        var prefix = $"{connectionId}:";
        foreach (var key in _declarations.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
                _declarations.TryRemove(key, out _);
        }

        foreach (var (key, pending) in _pending)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal) && _pending.TryRemove(key, out _))
                pending.Tcs.TrySetCanceled();
        }
    }

    private async Task<ClientToolOutcome> WaitForResultAsync(
        string connectionId,
        string callId,
        CancellationToken cancellationToken)
    {
        var key = PendingKey(connectionId, callId);
        var pending = new PendingCall(new TaskCompletionSource<ClientToolOutcome>(TaskCreationOptions.RunContinuationsAsynchronously));
        _pending[key] = pending;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(120));
        await using var reg = timeoutCts.Token.Register(() =>
        {
            if (_pending.TryRemove(key, out var removed))
                removed.Tcs.TrySetCanceled(timeoutCts.Token);
        });

        try
        {
            return await pending.Tcs.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ClientToolOutcome("客户端工具执行超时（120s）", true);
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }

    private static string Key(string connectionId, string agentId) => $"{connectionId}:{agentId}";
    private static string PendingKey(string connectionId, string callId) => $"{connectionId}:{callId}";

    private sealed record PendingCall(TaskCompletionSource<ClientToolOutcome> Tcs);

    private sealed class BrokerClientTool(
        ChatClientToolBroker broker,
        string connectionId,
        ClientToolDeclaration declaration) : IClientChatTool
    {
        public string Name => declaration.Name;
        public string Description => declaration.Description;
        public JsonElement Parameters => declaration.Parameters;

        public Task<ClientToolOutcome> ExecuteAsync(
            string callId,
            IReadOnlyDictionary<string, object?> arguments,
            CancellationToken cancellationToken)
            => broker.WaitForResultAsync(connectionId, callId, cancellationToken);
    }
}
