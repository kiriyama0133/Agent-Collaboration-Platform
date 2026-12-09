using System;
using System.IO;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 界面资源目录的定位规则。
///
/// 只有两个候选，刻意不做「往上找仓库根」那种模糊回退——发布产物与开发产物必须
/// 走同一条路径，否则「本机跑得好、打包后白屏」这类问题会反复出现。
///
/// 1. <c>AGENT_WEB_ROOT</c>：调试时指向别处的构建产物；
/// 2. 程序目录下的 <c>wwwroot</c>：由 <c>pnpm build:desktop</c> 同步进来，
///    csproj 负责把它拷到输出目录。开发（<c>dotnet run</c>）与发布用的是同一份。
/// </summary>
public static class WebRoot
{
    public static string Resolve()
    {
        var configured = Environment.GetEnvironmentVariable("AGENT_WEB_ROOT");

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        return Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }
}
