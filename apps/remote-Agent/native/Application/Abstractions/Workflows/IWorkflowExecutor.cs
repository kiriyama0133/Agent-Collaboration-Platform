namespace Maf.Agent.Application.Abstractions.Workflows;

/// <summary>
/// 无状态、强类型、可独立测试的 Workflow Executor 统一契约。
/// </summary>
public interface IWorkflowExecutor<in TInput, TOutput>
    where TInput : IInputType
    where TOutput : IOutputType
{
    ValueTask<TOutput> ExecuteAsync(
        TInput input,
        IWorkflowExecutionContext context,
        CancellationToken cancellationToken);
}
