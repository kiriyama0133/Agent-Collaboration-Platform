using System.Text.Json.Nodes;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 插件支持的宿主平台。值必须与清单里的字符串一致：<c>desktop</c> / <c>browser</c>。
///
/// 不用 enum：清单是跨语言契约（npm 侧是 zod 的字符串枚举），
/// 用 enum 就得在两处维护映射表，拼错了还要等反序列化才发现。
/// </summary>
public static class PluginPlatforms
{
    public const string Desktop = "desktop";
    public const string Browser = "browser";
}

/// <summary>Skill 的注入方式，对应清单里的 <c>skills[].mode</c>。</summary>
public static class SkillModes
{
    /// <summary>每轮只注入 name + description，模型命中时再读正文。</summary>
    public const string OnDemand = "on-demand";

    /// <summary>正文直接进 System Prompt（受宿主长度保护）。</summary>
    public const string Always = "always";
}

/// <summary>
/// 插件元数据。字段名与 <c>manifest.json</c> 的键完全对应，不做二次命名映射。
/// </summary>
public sealed record NativePluginMetadata
{
    /// <summary>插件 ID：小写字母、数字、点、下划线、短横线，如 <c>com.kiriyama.fs</c>。</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>semver，如 <c>1.2.0</c>。同 ID 的不同版本会共存于宿主，用于回滚。</summary>
    public required string Version { get; init; }

    public required string Description { get; init; }

    public string? Author { get; init; }

    /// <summary>包内相对路径的图标，如 <c>assets/icon.png</c>。</summary>
    public string? Icon { get; init; }

    /// <summary>
    /// 插件 GUID。缺省按 <c>id@version</c> 生成确定性 UUIDv5（与 npm 侧同一算法）：
    /// 下游插件用 <see cref="PluginDependency.Guid"/> 引用它时，重新打包也不会对不上。
    /// </summary>
    public string? Guid { get; init; }

    public IReadOnlyList<string> Platforms { get; init; } = [PluginPlatforms.Desktop];

    public IReadOnlyList<string> AppIds { get; init; } = ["*"];

    public IReadOnlyList<PluginConfigField> Config { get; init; } = [];

    public IReadOnlyList<PluginDependency> Dependencies { get; init; } = [];

    public IReadOnlyList<NativeSkill> Skills { get; init; } = [];
}

/// <summary>设置面板里的一个配置项。</summary>
public sealed record PluginConfigField
{
    public required string Key { get; init; }

    public required string Label { get; init; }

    /// <summary><c>string</c> / <c>number</c> / <c>boolean</c> / <c>secret</c>。</summary>
    public string Type { get; init; } = "string";

    public bool Required { get; init; }

    public string? Description { get; init; }

    public string? Placeholder { get; init; }

    /// <summary>缺省值。字符串、数值、布尔都放在 JSON 里，宿主按 <see cref="Type"/> 解释。</summary>
    public JsonNode? DefaultValue { get; init; }
}

/// <summary>前置插件依赖。启用/安装时宿主校验「已安装且 GUID 一致」。</summary>
public sealed record PluginDependency
{
    public required string Id { get; init; }

    /// <summary>目标插件的 GUID。留空时宿主只校验 ID——会松，但至少不会误判版本。</summary>
    public string? Guid { get; init; }

    public string? Name { get; init; }

    public string? Version { get; init; }
}

/// <summary>随插件携带的 Skill 文档（渐进式披露）。</summary>
public sealed record NativeSkill
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    /// <summary>包内相对路径，如 <c>skills/release-notes/SKILL.md</c>。与 <see cref="Content"/> 二选一。</summary>
    public string? File { get; init; }

    /// <summary>内联正文（短规则适合内联，长文档适合 file）。</summary>
    public string? Content { get; init; }

    public string Mode { get; init; } = SkillModes.OnDemand;
}
