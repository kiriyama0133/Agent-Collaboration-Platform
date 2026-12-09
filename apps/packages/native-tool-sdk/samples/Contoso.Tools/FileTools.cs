using Kiriyama.Agent.NativeToolSdk;
using Microsoft.Extensions.Logging;

namespace Contoso.Tools;

/// <summary>读取文本文件的参数。字段名即 JSON 的键（camelCase）。</summary>
public sealed record ReadTextArgs
{
    /// <summary>相对工作区的路径。也接受绝对路径，但必须落在工作区内。</summary>
    public required string Path { get; init; }

    /// <summary>最多读多少字节；超出的部分截断并在正文末尾标注。</summary>
    public int? MaxBytes { get; init; }
}

public sealed record WriteTextArgs
{
    public required string Path { get; init; }

    public required string Content { get; init; }
}

/// <summary>
/// 示例插件：按工作区读写文本文件。
///
/// 它刻意只做「安全的那部分」——所有路径都以工作区为根做解析与越界检查，
/// 因为原生插件和宿主同进程、同权限，唯一的安全边界就是作者自己写的这几行。
/// </summary>
public sealed class FileTools : NativeToolPlugin
{
    private const int DefaultMaxBytes = 64 * 1024;

    public override NativePluginMetadata Metadata => new()
    {
        Id = "com.kiriyama.example.files",
        Name = "示例文件工具",
        Version = "1.0.0",
        Description = "演示原生工具 SDK：读取与写入工作区内的文本文件。",
        Author = "kiriyama",
        Config =
        [
            new PluginConfigField
            {
                Key = "maxBytes",
                Label = "单次读取上限（字节）",
                Type = "number",
                Description = "超过这个大小的文件会被截断，避免把整份日志塞进上下文。",
                DefaultValue = DefaultMaxBytes,
            },
        ],
        Skills =
        [
            new NativeSkill
            {
                Name = "workspace-safety",
                Description = "写文件之前必须先读，改动要能解释。",
                Mode = SkillModes.Always,
                Content = """
                    # 工作区安全

                    - 任何路径都相对工作区解析，`..` 一律拒绝。
                    - 覆盖已有文件前先 `read_text`，确认改的是该改的地方。
                    - 不要把整份大文件读进来：先看大小，再决定是否分片。
                    """,
            },
        ],
    };

    [AgentTool("read_text", "读取工作区里的文本文件；超过上限会截断并标注。")]
    public async Task<AgentToolResult> ReadTextAsync(
        ReadTextArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        var path = Resolve(context, args.Path);
        if (!File.Exists(path))
        {
            throw new AgentToolException($"文件不存在：{args.Path}");
        }

        var limit = args.MaxBytes
            ?? (int)(context.Number("maxBytes", DefaultMaxBytes) ?? DefaultMaxBytes);

        await using var stream = File.OpenRead(path);
        var buffer = new byte[Math.Min(limit, 1024 * 1024)];
        var read = await stream.ReadAsync(buffer, cancellationToken);

        var text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
        var truncated = stream.Position < stream.Length;

        context.Logger.LogDebug("read_text {Path} bytes={Bytes} truncated={Truncated}", args.Path, read, truncated);

        return truncated
            ? AgentToolResult.Text(text + $"\n\n[已截断：文件共 {stream.Length} 字节，本次读取 {read} 字节]")
            : AgentToolResult.Text(text);
    }

    [AgentTool("write_text", "写入工作区里的文本文件，并返回改动前后的内容供宿主展示 diff。")]
    public async Task<AgentToolResult> WriteTextAsync(
        WriteTextArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        var path = Resolve(context, args.Path);
        var before = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken) : string.Empty;

        if (string.Equals(before, args.Content, StringComparison.Ordinal))
        {
            return AgentToolResult.Text($"内容未变化，未写入：{args.Path}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, args.Content, cancellationToken);

        return AgentToolResult
            .Text($"已写入 {args.Path}（{args.Content.Length} 字符）")
            .WithChange(args.Path, before, args.Content);
    }

    /// <summary>
    /// 把相对路径钉在工作区里。和宿主的 realpath 检查同一条规则：
    /// 解析后再比前缀，而不是只看字符串里有没有 <c>..</c>。
    /// </summary>
    private static string Resolve(AgentToolContext context, string path)
    {
        if (string.IsNullOrWhiteSpace(context.WorkspaceDir))
        {
            throw new AgentToolException("没有激活的工作区，无法解析路径。");
        }

        var root = Path.GetFullPath(context.WorkspaceDir);
        var full = Path.GetFullPath(Path.Combine(root, path));

        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new AgentToolException($"路径越界：{path}");
        }

        return full;
    }
}
