using MafService.Application.Boundaries.Conversations;

namespace MafService.Application.Agent;

/// <summary>
/// 跑完一整轮 agent 回合：调模型、执行工具、再喂回结果，一路产出结构化事件。
/// Hub 只负责把事件写进 SignalR 流，业务顺序都在这里.
/// </summary>
public interface IChatTurnRunner
{
    IAsyncEnumerable<ChatStreamEvent> RunAsync(
        Guid conversationId,
        string modelId,
        string endpoint,
        IReadOnlyList<ChatTurnMessage> messages,
        CancellationToken cancellationToken = default);
}
