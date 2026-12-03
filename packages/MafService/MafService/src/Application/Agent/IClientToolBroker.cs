using System.Text.Json;
using MafService.Application.Boundaries.Conversations;

namespace MafService.Application.Agent;

/// <summary>
/// 前端上报的工具声明：只有名字、描述和参数 Schema，实现留在浏览器里。
/// 后端据此造一个「代理工具」塞给模型，模型看不出它和本地工具的区别。
/// </summary>
public sealed record ClientToolDeclaration(string Name, string Description, JsonElement Parameters);

/// <summary>
/// 前端回填的执行结果。失败也走这里，runner 会把它当成普通 tool result 回给模型。
/// <para>
/// <see cref="Attachments"/> 是工具产出的图片（截图工具）：工具结果本身只能是文本，
/// 图片得由 runner 补成一条带 image content 的用户消息，模型才真的看得见。
/// </para>
/// </summary>
public sealed record ClientToolResult(
    string Result,
    bool Failed,
    IReadOnlyList<ChatAttachment>? Attachments = null);

/// <summary>
/// 客户端工具的执行通道。声明与等待都按 SignalR 连接隔离：
/// 同一个人开两个标签页，各自的工具集互不可见，也不会互相串结果。
/// <para>
/// 连接还不够：登录用户在同一浏览器里既有 Chat 又有 Agent 时，工具必须跟着「归属」走。
/// 声明连同 agentId 一起登记，解析时只有与会话 AgentId 相同才返回，
/// 这样即便两个前端共用一条连接，它们也不会互相把工具塞进对方的会话。
/// </para>
/// </summary>
public interface IClientToolBroker
{
    /// <summary>整表替换该连接的工具声明（前端每次连上、每次换项目都会重报一次）。agentId 为空时整表丢弃。</summary>
    void Register(string connectionId, string? agentId, IReadOnlyList<ClientToolDeclaration> declarations);

    /// <summary>连接断开时调用：丢掉声明，并让所有等结果的调用立刻失败。</summary>
    void Unregister(string connectionId);

    /// <summary>该连接在指定归属下可用的客户端工具。未上报、或归属不符时返回空集合，模型也就看不到这些工具。</summary>
    IReadOnlyList<IChatTool> Resolve(string connectionId, string? agentId);

    /// <summary>
    /// 登记一次调用并等待前端回填。超时、断连都返回 <see cref="ClientToolResult"/>（Failed = true），
    /// 不抛异常——整个 turn 不该因为一个前端工具没响应就结束。
    /// </summary>
    Task<ClientToolResult> RequestAsync(
        string connectionId,
        string callId,
        string toolName,
        JsonElement? arguments,
        CancellationToken cancellationToken);

    /// <summary>
    /// 前端回填结果。返回 false 表示该连接下没有这个 callId 的等待项——
    /// 通常是一次陈旧回填（turn 已取消 / 超时 / 重连换了 ConnectionId），不是协议错误。
    /// </summary>
    bool TryComplete(
        string connectionId,
        string callId,
        string result,
        bool failed,
        IReadOnlyList<ChatAttachment>? attachments = null);
}
