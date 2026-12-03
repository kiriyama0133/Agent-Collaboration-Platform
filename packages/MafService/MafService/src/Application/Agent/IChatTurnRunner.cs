using MafService.Application.Boundaries.Conversations;
using MafService.Application.Mcp;

namespace MafService.Application.Agent;

/// <summary>
/// 跑完一整轮 agent 回合：调模型、执行工具、再喂回结果，一路产出结构化事件。
/// Hub 只负责把事件写进 SignalR 流，业务顺序都在这里.
/// <para>
/// <c>connectionId</c> 是发起这一轮的 SignalR 连接。前端工具按连接隔离——
/// 同一用户的两个标签页各自持有自己的文件系统，不能靠 userId 之类的东西猜。
/// <c>agentId</c> 是会话的归属：只有该连接为同一归属上报的工具才会交给模型，
/// 这样 Chat 与 Agent 即使共用连接，也不会互相拿到对方的工具。
/// </para>
/// <para>
/// <c>maxRounds</c> 是前端按本机设置给的轮数上限，只对 Agent 归属生效（见 <see cref="TurnPolicy.For"/>）。
/// </para>
/// </summary>
public interface IChatTurnRunner
{
    IAsyncEnumerable<ChatStreamEvent> RunAsync(
        Guid conversationId,
        string agentId,
        string modelId,
        IReadOnlyList<ChatTurnMessage> messages,
        string connectionId,
        int? maxRounds = null,
        IReadOnlyList<McpServerConfigDto>? mcpConfigs = null,
        CancellationToken cancellationToken = default);
}
