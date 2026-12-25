namespace Maf.Design.Application;

public interface IChatEventPublisher
{
    ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken);
}

public interface IWorkflowExecutor<in TInput, TOutput>
{
    ValueTask<TOutput> ExecuteAsync(TInput input, CancellationToken cancellationToken);
}
