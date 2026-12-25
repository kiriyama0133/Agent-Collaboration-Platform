using Maf.Design.Application;
using Microsoft.Agents.AI.Workflows;

namespace Maf.Design.Infrastructure.Workflows.Maf;

internal static class MafExecutorAdapter
{
    public static ExecutorBinding Bind<TWorkflowInput, TExecutorInput, TOutput>(
        IWorkflowExecutor<TExecutorInput, TOutput> executor,
        string nodeName,
        Func<TWorkflowInput, TExecutorInput> mapInput,
        Func<TOutput, CancellationToken, ValueTask>? onCompleted = null)
    {
        Func<TWorkflowInput, IWorkflowContext, CancellationToken, ValueTask<TOutput>> handler = async (wfInput, _, ct) =>
        {
            var output = await executor.ExecuteAsync(mapInput(wfInput), ct);
            if (onCompleted is not null)
            {
                await onCompleted(output, ct);
            }
            return output;
        };

        return handler.BindAsExecutor(nodeName);
    }
}
