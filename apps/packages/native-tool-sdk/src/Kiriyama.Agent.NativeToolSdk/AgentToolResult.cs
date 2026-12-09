using System.Text.Json;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 工具执行结果。字段与 npm 侧 <c>ToolExecutionResult</c> 一一对应——
/// 两套 SDK（browser 用 npm、desktop 原生用 NuGet）产出的结果必须是同一种形状，
/// 否则宿主就要写两份渲染逻辑。
/// </summary>
public sealed record AgentToolResult
{
    /// <summary>给模型看的文本。可以是正文，也可以是 JSON 字符串（见 <see cref="Json{T}"/>）。</summary>
    public string Content { get; init; } = string.Empty;

    /// <summary>工具失败时为 <c>true</c>。宿主据此渲染错误态，模型也能看出「没成功」。</summary>
    public bool IsError { get; init; }

    /// <summary>文件改动（可选）：宿主用它做 diff 预览与撤销。</summary>
    public AgentToolFileChange? Change { get; init; }

    /// <summary>附带图片（可选）：宿主渲染成缩略图，而不是把 base64 塞进文本。</summary>
    public IReadOnlyList<AgentToolImage> Images { get; init; } = [];

    public static AgentToolResult Text(string content) => new() { Content = content };

    /// <summary>把结构化数据序列化成 JSON 正文。用缩进格式：工具结果最终是给人看的，不是压带宽的。</summary>
    public static AgentToolResult Json<T>(T value) => new()
    {
        Content = JsonSerializer.Serialize(value, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        }),
    };

    public static AgentToolResult Error(string message) => new() { Content = message, IsError = true };

    public AgentToolResult WithChange(string path, string before, string after) =>
        this with { Change = new AgentToolFileChange(path, before, after) };

    public AgentToolResult WithImages(params AgentToolImage[] images) =>
        this with { Images = images };
}

/// <summary>一次工具调用造成的文件改动。宿主用它画 diff。</summary>
public sealed record AgentToolFileChange(string Path, string Before, string After);

/// <summary>工具附带的图片。用 data URL 而不是磁盘路径：结果要能跨进程传到 WebView。</summary>
public sealed record AgentToolImage(string Name, string MediaType, string DataUrl, long Size);
