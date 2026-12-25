using System.Runtime.CompilerServices;
using Maf.Agent.Application;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基于 Microsoft Agent Framework (<c>ChatClientAgent</c>) 的 <see cref="IAgentRunner"/> 实现：
/// 完整保留工具并发调用、上下文裁切中间件、思维链与 Token 观测轨迹，以及取消令牌语义。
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
            request.Tools,
            request.MaxRounds,
            request.ContextTrimmerOverride);

        await foreach (var update in agent.RunStreamingAsync(request.Messages, cancellationToken: cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return new AgentRunUpdate(update.Text);
            }
        }
    }
}
