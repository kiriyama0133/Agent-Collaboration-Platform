using System.Text.Json.Nodes;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 安装完成后的微应用视图。字段名与前端 <c>InstalledRemoteAppDto</c> 一一对应——
/// 桥接层直接把整条序列化出去，不再做一次「翻译」，避免两处契约各自漂移。
/// </summary>
public sealed record InstalledRemoteAppDto(
    string Id,
    string FederationName,
    string Guid,
    string ActiveVersion,
    string? PreviousVersion,
    string InstallRoot,
    string EntryPath,
    JsonNode? Manifest,
    bool Enabled,
    long InstalledAt,
    long UpdatedAt);

public sealed record RemoteAppInstallResult(bool Ok, InstalledRemoteAppDto? App, string? Error)
{
    public static RemoteAppInstallResult Success(InstalledRemoteAppDto app) => new(true, app, null);

    public static RemoteAppInstallResult Failure(string error) => new(false, null, error);
}

/// <summary>工具插件的安装结果。前端用 <c>upgraded</c> 区分「新装」和「覆盖升级」。</summary>
public sealed record PluginInstallResult(bool Ok, InstalledPluginDto? Plugin, bool Upgraded, string? Error)
{
    public static PluginInstallResult Success(InstalledPluginDto plugin, bool upgraded) =>
        new(true, plugin, upgraded, null);

    public static PluginInstallResult Failure(string error) => new(false, null, false, error);
}

public sealed record InstalledPluginDto(
    string Id,
    JsonNode? Manifest,
    string InstallDir,
    bool Enabled,
    JsonObject Config,
    long InstalledAt,
    long UpdatedAt);
