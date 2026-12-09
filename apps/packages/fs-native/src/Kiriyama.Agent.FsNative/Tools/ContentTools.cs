using Kiriyama.Agent.NativeToolSdk;
using Kiriyama.Agent.FsNative.Arguments;
using Kiriyama.Agent.FsNative.Workspace;
using Microsoft.Extensions.Logging;

// 命名空间必须与 FsNativePlugin.cs 完全一致：partial 类跨命名空间会变成两个独立的类，
// 编译期不报错，运行时找不到任何工具。
namespace Kiriyama.Agent.FsNative;

/// <summary>读与写：一进一出，正好是「看懂了，改一下」这个最小闭环。</summary>
public sealed partial class FsNativePlugin
{
    [AgentTool("fs_native_read_file", "Read a UTF-8 text file from the local native workspace.")]
    public async Task<AgentToolResult> ReadFileAsync(
        ReadFileArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var workspace = ToolSupport.ResolveWorkspace(context);
        var path = VirtualPath.Normalize(args.Path);
        var maxChars = ToolSupport.PositiveInt(
            context.Number("maxReadChars"), FsNativeMetadata.DefaultMaxReadChars);

        context.Logger.LogInformation("read_file {Path}", path);

        var text = await Task.Run(() => workspace.ReadText(path), cancellationToken).ConfigureAwait(false);
        var lineCount = ToolSupport.LineCount(text);

        if (text.Length <= maxChars)
        {
            return AgentToolResult.Text($"{path} · {lineCount} lines\n\n{text}");
        }

        // 截断的标记必须写进正文：模型看不到「…more chars」就会把半个文件当成全文，
        // 然后基于缺失的后半段做修改
        var shown = ToolSupport.Truncate(text, maxChars);
        var hidden = text.Length - shown.Length;

        return AgentToolResult.Text(
            $"{path} · {lineCount} lines · truncated\n\n{shown}\n… [{hidden} more chars]");
    }

    [AgentTool(
        "fs_native_write_file",
        "Create or overwrite a UTF-8 text file in the local native workspace. " +
        "The parent directory must already exist; use fs_native_create_dir first.")]
    public async Task<AgentToolResult> WriteFileAsync(
        WriteFileArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var workspace = ToolSupport.ResolveWorkspace(context);
        var path = VirtualPath.Normalize(args.Path);

        context.Logger.LogInformation("write_file {Path}", path);

        var before = workspace.ReadTextOrEmpty(path);

        await Task.Run(() => workspace.WriteText(path, args.Content), cancellationToken).ConfigureAwait(false);

        var verb = before.Length == 0 ? "Created" : "Wrote";
        var summary =
            $"{verb} {path} ({ToolSupport.LineCount(args.Content)} lines, {args.Content.Length} chars).";

        return string.Equals(before, args.Content, StringComparison.Ordinal)
            ? AgentToolResult.Text(summary)
            : AgentToolResult.Text(summary).WithChange(path, before, args.Content);
    }
}
