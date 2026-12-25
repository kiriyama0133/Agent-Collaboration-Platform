using System.Threading.Channels;
using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基于 <see cref="ChannelWriter{T}"/> 的 <see cref="IChatEventPublisher"/> 基础设施实现。
/// </summary>
public sealed class ChannelChatEventPublisher(ChannelWriter<ChatStreamEvent> writer) : IChatEventPublisher
{
    public ValueTask PublishAsync(ChatStreamEvent chatEvent, CancellationToken cancellationToken)
        => writer.WriteAsync(chatEvent, cancellationToken);
}
