using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maf.Chat.Application;

public readonly record struct ChatAgentRunUpdate(string TextDelta);

public interface IChatAgentRunner
{
    IAsyncEnumerable<ChatAgentRunUpdate> RunStreamingAsync(
        ChatClientAgent agent,
        IReadOnlyList<ChatMessage> messages,
        CancellationToken cancellationToken);
}
