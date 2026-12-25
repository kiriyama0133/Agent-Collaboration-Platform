namespace Maf.Chat.Application;

public interface IChatEventPublisher
{
    ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken);
}
