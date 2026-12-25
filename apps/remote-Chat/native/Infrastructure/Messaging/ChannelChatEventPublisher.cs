using System.Threading.Channels;
using Maf.Chat.Application;

namespace Maf.Chat.Infrastructure;

public sealed class ChannelChatEventPublisher(ChannelWriter<ChatStreamEvent> writer) : IChatEventPublisher
{
    public ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken)
        => writer.WriteAsync(chatEvent, cancellationToken);
}
