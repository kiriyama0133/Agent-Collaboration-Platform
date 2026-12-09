using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Install;
using Microsoft.Extensions.Logging;

namespace Kiriyama.AgentDesktop.Bridge.Handlers;

/// <summary>
/// 原生工具插件的安装与配置。
///
/// 与微应用那一组的分界线：插件给宿主**加工具**，所以它的生命周期挂在宿主上；
/// 微应用是**一个页面**，有独立的入口和版本。两者共用的只有「解包 + 校验 + 落盘」。
/// </summary>
public sealed class PluginBridgeHandler : IBridgeHandler
{
    private readonly PluginInstaller _installer;
    private readonly AppPaths _paths;
    private readonly ILogger<PluginBridgeHandler> _logger;

    public PluginBridgeHandler(
        PluginInstaller installer,
        AppPaths paths,
        ILogger<PluginBridgeHandler> logger)
    {
        _installer = installer;
        _paths = paths;
        _logger = logger;
    }

    public bool CanHandle(string method) => method.StartsWith("plugins.", StringComparison.Ordinal);

    public async Task<BridgeOutcome> HandleAsync(string method, JsonNode? parameters)
    {
        switch (method)
        {
            case "plugins.list":
                return BridgeOutcome.Success(await _installer.ListAsync());

            case "plugins.installFromPath":
            {
                var sourcePath = BridgeJson.Text(parameters, "sourcePath") ?? "";
                return BridgeOutcome.Success(await _installer.InstallAsync(sourcePath));
            }

            /// 内容上传：渲染侧拿不到真实路径时（WebView 的 File 不带路径）走这里。
            /// 落成暂存目录 → 交给同一个安装器，之后和路径安装没有任何区别。
            case "plugins.installFromUpload":
            {
                var staged = await PackageUpload.StageAsync(_paths.StagingRoot, BridgeJson.Read<PackageUploadRequest>(parameters));

                try
                {
                    var result = await _installer.InstallAsync(staged.Root);
                    _logger.LogInformation(
                        "从上传内容安装插件：entries={Count} ok={Ok}",
                        BridgeJson.Read<PackageUploadRequest>(parameters).Entries?.Count ?? 0,
                        result.Ok);

                    return BridgeOutcome.Success(result);
                }
                finally
                {
                    await staged.DisposeAsync();
                }
            }

            case "plugins.uninstall":
                return BridgeOutcome.Success(
                    await _installer.UninstallAsync(BridgeJson.Text(parameters, "pluginId") ?? ""));

            case "plugins.setEnabled":
            {
                var pluginId = BridgeJson.Text(parameters, "pluginId") ?? "";
                var enabled = BridgeJson.Flag(parameters, "enabled");

                return BridgeOutcome.Success(await _installer.SetEnabledAsync(pluginId, enabled));
            }

            case "plugins.updateConfig":
            {
                var pluginId = BridgeJson.Text(parameters, "pluginId") ?? "";
                var patch = BridgeJson.Object(parameters, "config") ?? new JsonObject();

                return BridgeOutcome.Success(await _installer.UpdateConfigAsync(pluginId, patch));
            }

            case "plugins.readSkill":
                return BridgeOutcome.Success(await _installer.ReadSkillAsync(
                    BridgeJson.Text(parameters, "pluginId") ?? "",
                    BridgeJson.Text(parameters, "skillName") ?? ""));

            case "plugins.readScript":
                return BridgeOutcome.Success(await _installer.ReadScriptAsync(
                    BridgeJson.Text(parameters, "pluginId") ?? "",
                    BridgeJson.Text(parameters, "relativePath") ?? ""));

            case "plugins.invokeTool":
                // native 工具的执行宿主（进程隔离 + 超时 + 输出协议）还没落地。
                // 这里给一个明确的能力缺失，而不是假装成功返回空内容——
                // 后者会让 agent 以为工具跑过了、拿着空结果继续推理。
                _logger.LogInformation("plugins.invokeTool 尚未实现（native 执行宿主待接入）");
                return BridgeOutcome.Failure(
                    "not_implemented",
                    "native 工具的执行宿主尚未接入当前 Avalonia 宿主；browser 插件请改用 readScript 加载脚本。");

            default:
                return BridgeOutcome.Failure("invalid_request", $"未知的插件方法：{method}");
        }
    }
}
