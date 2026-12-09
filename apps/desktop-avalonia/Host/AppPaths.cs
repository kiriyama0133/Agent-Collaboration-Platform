using System;
using System.IO;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 宿主数据目录。
///
/// 用 <see cref="Environment.SpecialFolder.ApplicationData"/> 而不是手拼 <c>~/.config</c>：
/// 这个枚举在 Linux 是 <c>$XDG_CONFIG_HOME</c>、Windows 是 <c>%APPDATA%</c>、macOS 是
/// <c>~/Library/Application Support</c>，正好与 Electron 的 <c>userData</c> 同一口径。
/// </summary>
public sealed class AppPaths
{
    /// <summary>应用数据根。</summary>
    public string Root { get; }

    /// <summary>应用级文件系统的作用域根（`scope.kind === 'app'` 落在这里）。</summary>
    public string Workspace => Path.Combine(Root, "workspace");

    public string ProjectsFile => Path.Combine(Root, "projects.json");

    public string SettingsFile => Path.Combine(Root, "settings.json");

    /// <summary>微应用私有存储根：<c>app-data/&lt;appId&gt;/</c>。</summary>
    public string AppDataRoot => Path.Combine(Root, "app-data");

    /// <summary>已安装微应用的落盘位置：<c>apps/&lt;id&gt;/&lt;version&gt;/</c>。</summary>
    public string RemoteAppsRoot => Path.Combine(Root, "apps");

    /// <summary>原生工具插件：<c>plugins/&lt;id&gt;/</c>。</summary>
    public string PluginsRoot => Path.Combine(Root, "plugins");

    /// <summary>
    /// 宿主自有的状态目录。
    ///
    /// 与 <c>apps/</c>、<c>plugins/</c> 分开：那两个是「被安装物」，目录内容由安装包决定；
    /// 这里只放宿主写的账本，删掉它等于「忘记装过什么」，但不会连文件一起删。
    /// </summary>
    public string StateRoot => Path.Combine(Root, "state");

    /// <summary>解包暂存区。安装要么原子完成、要么什么都没发生，中途失败不会留下半个应用。</summary>
    public string StagingRoot => Path.Combine(Root, "staging");

    public string RemoteAppsStateFile => Path.Combine(StateRoot, "remote-apps.json");

    public string PluginsStateFile => Path.Combine(StateRoot, "tool-plugins.json");

    public string PermissionStateFile => Path.Combine(StateRoot, "permissions.json");

    public AppPaths(string? root = null)
    {
        Root = Path.GetFullPath(root ?? DefaultRoot());
    }

    public static string DefaultRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "kiriyama-agent");

    /// <summary>确保根目录存在；文件系统与设置都需要它，启动时调一次。</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Workspace);
        Directory.CreateDirectory(AppDataRoot);
        Directory.CreateDirectory(RemoteAppsRoot);
        Directory.CreateDirectory(PluginsRoot);
        Directory.CreateDirectory(StateRoot);
        Directory.CreateDirectory(StagingRoot);
    }

    /// <summary>某个微应用的私有目录（调用方负责校验 appId 不含路径分隔符）。</summary>
    public string AppDataDir(string appId) => Path.Combine(AppDataRoot, appId);
}
