using System.Collections.Concurrent;
using Maf.Agent.Application.Abstractions.Workflows;
using Microsoft.Agents.AI.Workflows;

namespace Maf.Agent.Infrastructure.Workflows.Maf;

/// <summary>
/// MAF 1.29.0 <see cref="IWorkflowContext"/> 适配器：
/// 统一使用共享 Scope (<see cref="WorkflowStateKeys.SharedScope"/>) 桥接 <c>ReadStateAsync</c> 与 <c>QueueStateUpdateAsync</c>，
/// 使跨节点、跨 Superstep（如跨越 RequestPort）的运行期状态共享与 Checkpoint 序列化自动生效。
/// </summary>
public sealed class MafWorkflowExecutionContext(
    IWorkflowContext mafContext,
    string scopeName = WorkflowStateKeys.SharedScope) : IWorkflowExecutionContext
{
    public ValueTask SetStateAsync<T>(string key, T value, CancellationToken cancellationToken)
        => mafContext.QueueStateUpdateAsync(key, value, scopeName, cancellationToken);

    public ValueTask<T?> GetStateAsync<T>(string key, CancellationToken cancellationToken)
        => mafContext.ReadStateAsync<T>(key, scopeName, cancellationToken);
}

/// <summary>
/// 轻量级内存上下文实现：供单测与不经由 MAF 图引擎的短回合 Executor 直接调用复用。
/// </summary>
public sealed class InMemoryWorkflowExecutionContext : IWorkflowExecutionContext
{
    private readonly ConcurrentDictionary<string, object?> _state = new(StringComparer.Ordinal);

    public ValueTask SetStateAsync<T>(string key, T value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _state[key] = value;
        return ValueTask.CompletedTask;
    }

    public ValueTask<T?> GetStateAsync<T>(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_state.TryGetValue(key, out var raw) && raw is T typed)
        {
            return ValueTask.FromResult<T?>(typed);
        }
        return ValueTask.FromResult<T?>(default);
    }
}
