using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 已安装微应用的宿主侧记录（<c>state/remote-apps.json</c>）。
///
/// 为什么不把清单解析成强类型：manifest 的前端契约还会长（dock、settingsTab、
/// 未来的 slot 声明），C# 侧只需要<b>几个字段</b>来做路由与版本管理。
/// 把整份 JSON 原样存下来，宿主升级后不需要重新安装就能读出新增字段，
/// 也就不会出现「宿主不认识某个字段 ⇒ 丢掉它 ⇒ 微应用坏掉」。
/// </summary>
public sealed class RemoteAppRecord
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("federationName")]
    public string FederationName { get; set; } = "";

    [JsonPropertyName("guid")]
    public string Guid { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("activeVersion")]
    public string ActiveVersion { get; set; } = "";

    [JsonPropertyName("previousVersion")]
    public string? PreviousVersion { get; set; }

    /// <summary>应用目录（<c>apps/&lt;id&gt;</c>），不含版本号。</summary>
    [JsonPropertyName("installRoot")]
    public string InstallRoot { get; set; } = "";

    /// <summary>原样的 app.manifest.json 内容。</summary>
    [JsonPropertyName("manifest")]
    public JsonNode? Manifest { get; set; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("installedAt")]
    public long InstalledAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public long UpdatedAt { get; set; }
}

public sealed class RemoteAppStateDocument
{
    [JsonPropertyName("apps")]
    public List<RemoteAppRecord> Apps { get; set; } = [];
}

/// <summary>已安装原生工具插件的宿主侧记录（<c>state/tool-plugins.json</c>）。</summary>
public sealed class ToolPluginRecord
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary><c>native</c>（宿主进程内执行）或 <c>browser</c>（渲染进程加载脚本）。</summary>
    [JsonPropertyName("runtime")]
    public string Runtime { get; set; } = "browser";

    [JsonPropertyName("installDir")]
    public string InstallDir { get; set; } = "";

    [JsonPropertyName("manifest")]
    public JsonNode? Manifest { get; set; }

    /// <summary>用户在设置页填过的值。升级时按 manifest 的 config 合并，不会把已填内容冲掉。</summary>
    [JsonPropertyName("config")]
    public Dictionary<string, JsonNode?> Config { get; set; } = [];

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("installedAt")]
    public long InstalledAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public long UpdatedAt { get; set; }
}

public sealed class ToolPluginStateDocument
{
    [JsonPropertyName("plugins")]
    public List<ToolPluginRecord> Plugins { get; set; } = [];
}
