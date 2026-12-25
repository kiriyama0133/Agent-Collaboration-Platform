using Maf.Agent.Application.Abstractions.Workflows;
using Microsoft.Agents.AI.Workflows;

namespace Maf.Agent.Infrastructure.Workflows.Maf;

/// <summary>
/// MAF Workflow 节点适配器：
/// 仅负责将 MAF <see cref="IWorkflowContext"/> 包装为 <see cref="MafWorkflowExecutionContext"/>、调用无状态应用层 Executor、
/// 并转换节点输入输出与传播 <see cref="CancellationToken"/>；不包含任何业务逻辑。
/// </summary>
public sealed class MafExecutorAdapter : IMafExecutorAdapter
{
    public ExecutorBinding Bind<TInput, TOutput>(
        IWorkflowExecutor<TInput, TOutput> executor,
        string nodeName,
        Func<TOutput, IWorkflowExecutionContext, CancellationToken, ValueTask>? onCompleted = null)
        where TInput : IInputType
        where TOutput : IOutputType
    {
        Func<TInput, IWorkflowContext, CancellationToken, ValueTask<TOutput>> handler = async (input, mafContext, ct) =>
        {
            var execContext = new MafWorkflowExecutionContext(mafContext);
            var output = await executor.ExecuteAsync(input, execContext, ct);
            if (onCompleted is not null)
            {
                await onCompleted(output, execContext, ct);
            }
            return output;
        };

        return handler.BindAsExecutor(nodeName);
    }

    public ExecutorBinding Bind<TWorkflowInput, TExecutorInput, TOutput, TWorkflowOutput>(
        IWorkflowExecutor<TExecutorInput, TOutput> executor,
        string nodeName,
        Func<TWorkflowInput, IWorkflowExecutionContext, CancellationToken, ValueTask<TExecutorInput>> mapInputAsync,
        Func<TOutput, IWorkflowExecutionContext, CancellationToken, ValueTask<TWorkflowOutput>> mapOutputAsync)
        where TExecutorInput : IInputType
        where TOutput : IOutputType
    {
        Func<TWorkflowInput, IWorkflowContext, CancellationToken, ValueTask<TWorkflowOutput>> handler = async (wfInput, mafContext, ct) =>
        {
            var execContext = new MafWorkflowExecutionContext(mafContext);
            var execInput = await mapInputAsync(wfInput, execContext, ct);
            var output = await executor.ExecuteAsync(execInput, execContext, ct);
            return await mapOutputAsync(output, execContext, ct);
        };

        return handler.BindAsExecutor(nodeName);
    }

    public IWorkflowExecutionContext CreateStandaloneContext() => new InMemoryWorkflowExecutionContext();
}
