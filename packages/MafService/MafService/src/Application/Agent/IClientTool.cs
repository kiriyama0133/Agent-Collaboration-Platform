using Microsoft.Extensions.AI;

namespace MafService.Application.Agent;

/// <summary>
/// 实现在前端（浏览器 OPFS / Electron 主进程）的工具。
/// 后端只知道它的名字与 Schema，调用时把请求推给发起这一轮的连接并等结果。
/// </summary>
public interface IClientTool : IChatTool
{
    /// <summary>
    /// <paramref name="callId"/> 必须原样使用模型给的那个 id ——
    /// 结果要靠它和 <see cref="FunctionResultContent"/> 配对，换一个 id 下一轮直接 400。
    /// </summary>
    Task<ClientToolResult> InvokeAsync(
        string callId,
        IDictionary<string, object?>? arguments,
        CancellationToken cancellationToken);
}
