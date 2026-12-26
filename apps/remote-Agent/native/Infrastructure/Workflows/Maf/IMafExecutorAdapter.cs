using Maf.Agent.Application.Abstractions.Workflows;
using Microsoft.Agents.AI.Workflows;

namespace Maf.Agent.Infrastructure.Workflows.Maf;

/// <summary>
/// 将纯业务无状态 <see cref="IWorkflowExecutor{TInput, TOutput}"/> 适配为 MAF <see cref="ExecutorBinding"/> 的边界抽象。
/// 具体实现位于 <c>Infrastructure/Workflows/Maf/MafExecutorAdapter.cs</c>。
/// </summary>
public interface IMafExecutorAdapter
{
    ExecutorBinding Bind<TInput, TOutput>(
        IWorkflowExecutor<TInput, TOutput> executor,
        string nodeName,
        Func<TOutput, IWorkflowExecutionContext, CancellationToken, ValueTask>? onCompleted = null)
        where TInput : IInputType
        where TOutput : IOutputType;

    ExecutorBinding Bind<TWorkflowInput, TExecutorInput, TOutput, TWorkflowOutput>(
        IWorkflowExecutor<TExecutorInput, TOutput> executor,
        string nodeName,
        Func<TWorkflowInput, IWorkflowExecutionContext, CancellationToken, ValueTask<TExecutorInput>> mapInputAsync,
        Func<TOutput, IWorkflowExecutionContext, CancellationToken, ValueTask<TWorkflowOutput>> mapOutputAsync)
        where TExecutorInput : IInputType
        where TOutput : IOutputType;

    IWorkflowExecutionContext CreateStandaloneContext();
}
