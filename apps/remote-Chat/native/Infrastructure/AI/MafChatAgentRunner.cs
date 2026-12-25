using System.Runtime.CompilerServices;
using Maf.Chat.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Maf.Chat.Infrastructure;

public sealed class MafChatAgentRunner : IChatAgentRunner
{
    public async IAsyncEnumerable<ChatAgentRunUpdate> RunStreamingAsync(
        ChatClientAgent agent,
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var update in agent.RunStreamingAsync(messages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return new ChatAgentRunUpdate(update.Text);
            }
        }
    }
}
