using System.Runtime.CompilerServices;
using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基于 Microsoft Agent Framework (<c>ChatClientAgent</c>) 的 <see cref="IAgentRunner"/> 实现：
/// 在基础设施边界将纯应用层 <see cref="TurnMessage"/> 转换为 AI SDK <see cref="Microsoft.Extensions.AI.ChatMessage"/> 并执行流式推理。
/// </summary>
public sealed class MafAgentRunner(AgentBuilder agentBuilder) : IAgentRunner
{
    public async IAsyncEnumerable<AgentRunUpdate> RunStreamingAsync(
        AgentRunRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var agent = agentBuilder(
            request.AgentName,
            request.Instructions,
            request.ToolFilter,
            request.MaxRounds);

        var sdkMessages = AgentMessageFactory.BuildMessages(request.Messages);
        await foreach (var update in agent.RunStreamingAsync(sdkMessages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return new AgentRunUpdate(update.Text);
            }
        }
    }
}
