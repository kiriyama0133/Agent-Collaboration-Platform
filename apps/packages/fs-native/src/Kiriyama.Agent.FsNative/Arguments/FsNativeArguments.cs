using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Kiriyama.Agent.FsNative.Arguments;

/// <summary>
/// 六个工具的参数字面量。
///
/// 这些 record 不只是「反序列化的目标」：SDK 用 <c>JsonSchemaExporter</c> 从它们导出
/// 给模型看的 JSON Schema，所以 <see cref="DescriptionAttribute"/> 上的文字就是模型看到的
/// 参数说明——写清楚「该给什么样的值」比写清楚「这个字段叫什么」有用得多。
///
/// 键名与 fs-node 一个不差：<c>old_string</c> / <c>replace_all</c> 保持 snake_case。
/// 模型是在两套工具之间平移的，同一个动作有两套拼写，迟早会拼错一次。
/// </summary>
public sealed record ListDirectoryArgs
{
    [JsonPropertyName("path")]
    [Description("Absolute workspace path such as \"/\" or \"/src\". Defaults to \"/\".")]
    public string? Path { get; init; }
}

public sealed record ReadFileArgs
{
    [JsonPropertyName("path")]
    [Description("Absolute workspace path, e.g. \"/README.md\".")]
    public required string Path { get; init; }
}

public sealed record WriteFileArgs
{
    [JsonPropertyName("path")]
    [Description("Absolute workspace path, e.g. \"/src/main.cs\". The parent directory must already exist.")]
    public required string Path { get; init; }

    [JsonPropertyName("content")]
    [Description("Full new file content.")]
    public required string Content { get; init; }
}

public sealed record EditFileArgs
{
    [JsonPropertyName("path")]
    [Description("Absolute workspace path.")]
    public required string Path { get; init; }

    [JsonPropertyName("old_string")]
    [Description("Exact existing text to replace.")]
    public required string OldString { get; init; }

    [JsonPropertyName("new_string")]
    [Description("Replacement text. Empty string deletes the snippet.")]
    public required string NewString { get; init; }

    [JsonPropertyName("replace_all")]
    [Description("Replace every occurrence instead of requiring a unique match. Defaults to false.")]
    public bool? ReplaceAll { get; init; }
}

public sealed record CreateDirectoryArgs
{
    [JsonPropertyName("path")]
    [Description("Absolute workspace path, e.g. \"/src/components\".")]
    public required string Path { get; init; }
}

public sealed record DeleteEntryArgs
{
    [JsonPropertyName("path")]
    [Description("Absolute workspace path to delete. Directories are removed recursively.")]
    public required string Path { get; init; }
}
