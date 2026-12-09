using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// <c>manifest.json</c> 的强类型形态。
///
/// 属性名用 <see cref="JsonPropertyNameAttribute"/> 一个个钉死，而不是靠命名策略：
/// 这份 JSON 是跨语言的公开契约（宿主用 zod 校验、插件市场按它索引），
/// 一次全局策略调整就可能把 <c>appIds</c> 写成 <c>AppIds</c>，那是最难查的一类故障。
/// </summary>
public sealed class PluginManifestDocument
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // config[] / skills[] / dependencies[] 这几组嵌套对象没有逐属性标注，
        // 靠这条策略落成 camelCase。漏掉它，清单里就会出现 Name / Mode 这种大写键，
        // 而宿主的 zod 契约只认小写——表现是「skills[].name 不能为空」这种莫名其妙的话。
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // 中文描述要原样可读：转成 \uXXXX 之后，人眼在包里看不到任何有效信息
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("guid")]
    public required string PluginId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("icon")]
    public string? Icon { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    /// <summary>恒定 <c>native</c>：这个 SDK 产出的插件都由宿主原生执行。</summary>
    [JsonPropertyName("runtime")]
    public string Runtime { get; init; } = "native";

    [JsonPropertyName("platforms")]
    public required IReadOnlyList<string> Platforms { get; init; }

    [JsonPropertyName("appIds")]
    public required IReadOnlyList<string> AppIds { get; init; }

    [JsonPropertyName("dependencies")]
    public required IReadOnlyList<PluginDependency> Dependencies { get; init; }

    [JsonPropertyName("config")]
    public required IReadOnlyList<PluginConfigField> Config { get; init; }

    [JsonPropertyName("tools")]
    public required IReadOnlyList<ManifestToolEntry> Tools { get; init; }

    [JsonPropertyName("skills")]
    public required IReadOnlyList<NativeSkill> Skills { get; init; }

    /// <summary>序列化成清单文件内容。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, WriteOptions) + "\n";

    /// <summary>序列化成 JSON 节点，便于嵌进别的响应（比如 <c>plugins.list</c> 的 DTO）。</summary>
    public JsonObject ToJsonObject() =>
        JsonSerializer.SerializeToNode(this, WriteOptions) as JsonObject
        ?? throw new InvalidOperationException("清单序列化失败。");
}

/// <summary>清单里的一条工具声明。</summary>
public sealed class ManifestToolEntry
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    /// <summary>
    /// 实现该工具的文件，相对包根。
    ///
    /// .NET 插件的全部工具都在同一个程序集里，所以这里是**程序集**的相对路径
    /// （如 <c>lib/Contoso.Tools.dll</c>），而不是「一个工具一个文件」。
    /// 宿主加载插件时按它定位程序集，再按 <see cref="Name"/> 找工具。
    /// </summary>
    [JsonPropertyName("file")]
    public string? File { get; init; }

    [JsonPropertyName("platforms")]
    public IReadOnlyList<string>? Platforms { get; init; }

    [JsonPropertyName("appIds")]
    public IReadOnlyList<string>? AppIds { get; init; }

    [JsonPropertyName("parameters")]
    public required JsonNode Parameters { get; init; }
}
