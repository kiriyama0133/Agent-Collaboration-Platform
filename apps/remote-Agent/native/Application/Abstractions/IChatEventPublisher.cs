namespace Maf.Agent.Application;

/// <summary>
/// 聊天流事件发布抽象：隔离 Workflow/Executor 与底层 <c>ChannelWriter&lt;ChatStreamEvent&gt;</c>。
/// </summary>
public interface IChatEventPublisher
{
    ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken);
}
