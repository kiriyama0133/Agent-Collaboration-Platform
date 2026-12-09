using System.Text.Json.Nodes;
using Kiriyama.Agent.NativeToolSdk;

namespace Kiriyama.Agent.FsNative;

/// <summary>
/// 清单元数据。字段与 fs-node 的 <c>plugin-manifest.ts</c> 逐项对齐：
/// 同样的 id 规则、同样的配置键、同样的默认值。
///
/// 换执行引擎不该让用户重填一遍设置，也不该让依赖它的插件（按 GUID 引用）失配——
/// 所以这里连 GUID 都是用 <see cref="PluginGuid.For"/> 现算的，而不是抄一份常量：
/// 抄常量意味着改版本号时要记得改两处，总有一次会忘。
/// </summary>
internal static class FsNativeMetadata
{
    public const string PluginId = "com.kiriyama.fs-native";

    public const string Version = "1.0.0";

    public const int DefaultMaxReadChars = 6_000;

    public const int DefaultMaxListedEntries = 200;

    /// <summary>元数据是不可变的、装插件期间会被反复读，建一次就够了。</summary>
    public static NativePluginMetadata Value { get; } = Create();

    private static NativePluginMetadata Create() => new()
    {
        Id = PluginId,
        Name = "Native Local Filesystem",
        Version = Version,
        Description =
            "Desktop .NET native filesystem plugin (list, read, write, edit, mkdir, delete) " +
            "confined safely inside the active project workspace.",
        Author = "Kiriyama Agent",
        Icon = "icon.svg",
        Platforms = [PluginPlatforms.Desktop],
        AppIds = ["remote-agent"],
        // 不声明前置依赖：工作区路径由宿主在调用时经 AgentToolContext.WorkspaceDir 传进来，
        // 本插件自己不读任何别的插件。fs-node 那份清单里的 com.kiriyama.fs 依赖是历史包袱
        // （核心 fs 插件与它共享同一套虚拟路径语义），对 native 侧不成立——
        // 声明了只会让安装/启用时弹「缺少 com.kiriyama.fs」的假警告。
        Dependencies = [],
        Config =
        [
            new PluginConfigField
            {
                Key = "rootDir",
                Label = "Default Workspace Root",
                Type = "string",
                Required = false,
                Description = "Fallback local directory when the host does not pass workspaceDir.",
                // 与 fs-node 的 placeholder 保持一致：填的是本机真实目录，不是虚拟路径
                Placeholder = "/path/to/project",
            },
            new PluginConfigField
            {
                Key = "maxReadChars",
                Label = "Max Read Characters",
                Type = "number",
                Required = false,
                DefaultValue = JsonValue.Create(DefaultMaxReadChars),
            },
            new PluginConfigField
            {
                Key = "maxListedEntries",
                Label = "Max Listed Entries",
                Type = "number",
                Required = false,
                DefaultValue = JsonValue.Create(DefaultMaxListedEntries),
            },
        ],
    };
}
