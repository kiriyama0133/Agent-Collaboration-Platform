using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Bridge;

/// <summary>
/// 一类桥方法的分派单元。
///
/// 为什么拆：所有能力塞进一个 <c>switch</c> 时，桥文件会变成两千行，
/// 每加一个能力都要动同一个文件、同一次编译、同一片冲突区。按领域拆开之后，
/// 「安装」和「窗口」互不相识，加能力只是加一个类。
/// </summary>
public interface IBridgeHandler
{
    /// <summary>是否认领这个方法名。第一个认领的 handler 负责到底，不会继续往下传。</summary>
    bool CanHandle(string method);

    Task<BridgeOutcome> HandleAsync(string method, JsonNode? parameters);
}
