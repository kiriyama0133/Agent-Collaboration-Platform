using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Style;
using Kiriyama.AgentDesktop.Shell;

namespace Kiriyama.AgentDesktop.Bridge.Handlers;

/// <summary>
/// 窗口控制与拖放路径解析。
///
/// 这两件事放在一起，是因为它们都只依赖「窗口存在」这一件事：
/// 前者改窗口状态，后者读原生拖放事件攒下的路径缓存。都不碰磁盘、不碰安装。
/// </summary>
public sealed class WindowBridgeHandler : IBridgeHandler
{
    private readonly WindowHost _windowHost;
    private readonly WindowBridge _bridge;

    public WindowBridgeHandler(WindowHost windowHost, WindowBridge bridge)
    {
        _windowHost = windowHost;
        _bridge = bridge;
    }

    public bool CanHandle(string method) =>
        method.StartsWith("window.", StringComparison.Ordinal)
        || string.Equals(method, "host.resolveLocalPath", StringComparison.Ordinal)
        || string.Equals(method, "host.pickDirectory", StringComparison.Ordinal);

    public Task<BridgeOutcome> HandleAsync(string method, JsonNode? parameters)
    {
        switch (method)
        {
            case "window.minimize":
                _windowHost.Minimize();
                return Done();

            case "window.toggleMaximize":
                _windowHost.ToggleMaximize();
                return Done();

            case "window.close":
                _windowHost.Close();
                return Done();

            case "window.state":
                return Done(new { maximized = _windowHost.IsMaximized });

            case "window.setTheme":
            {
                // 主题的所有权在前端：它读自己当前的 MD3 变量（getComputedStyle）报上来，
                // 宿主只做镜像。这样 WebView 里切主题时，窗口 chrome 不会留在旧配色。
                var theme = BridgeJson.Read<ThemeDto>(parameters);
                var palette = ThemePalette.TryCreate(
                    theme.Dark ?? true,
                    theme.Surface,
                    theme.OnSurface,
                    theme.Card,
                    theme.Outline);

                if (palette is null)
                {
                    return Fail("invalid_request", "主题色无法解析（宿主只认 #rrggbb），已保持现有配色");
                }

                _bridge.ApplyTheme(palette);
                return Done();
            }

            case "host.resolveLocalPath":
            {
                var name = BridgeJson.Text(parameters, "name");
                if (string.IsNullOrEmpty(name))
                {
                    return Fail("invalid_request", "缺少文件名");
                }

                return Done(_bridge.ResolveDroppedPath(name));
            }

            // 拖放走不通时的替代入口：让用户自己指一个安装包（文件夹或 .zip）。
            // 也是大包（超过内容上传上限）唯一可行的本机路径。
            case "host.pickDirectory":
                return PickDirectoryAsync(parameters);

            default:
                return Fail("invalid_request", $"未知的窗口方法：{method}");
        }
    }

    private async Task<BridgeOutcome> PickDirectoryAsync(JsonNode? parameters)
    {
        var title = BridgeJson.Text(parameters, "title");

        var path = await _bridge.PickDirectoryAsync(
            string.IsNullOrWhiteSpace(title) ? "选择安装包文件夹" : title);

        return BridgeOutcome.Success(path);
    }

    private static Task<BridgeOutcome> Done(object? value = null) =>
        Task.FromResult(BridgeOutcome.Success(value));

    private static Task<BridgeOutcome> Fail(string code, string message) =>
        Task.FromResult(BridgeOutcome.Failure(code, message));
}
