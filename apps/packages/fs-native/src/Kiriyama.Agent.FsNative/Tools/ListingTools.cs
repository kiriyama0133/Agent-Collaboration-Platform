using System.Globalization;
using Kiriyama.Agent.NativeToolSdk;
using Kiriyama.Agent.FsNative.Arguments;
using Kiriyama.Agent.FsNative.Workspace;
using Microsoft.Extensions.Logging;

// 命名空间必须与 FsNativePlugin.cs 完全一致：partial 类跨命名空间会变成两个独立的类，
// 编译期不报错，运行时找不到任何工具。
namespace Kiriyama.Agent.FsNative;

/// <summary>列目录：模型认识一个陌生项目的第一步。</summary>
public sealed partial class FsNativePlugin
{
    /// <summary>
    /// 目录优先、目录内按名字排。用 NumberingOrdering 是为了让 <c>step2</c> 排在 <c>step10</c> 前面——
    /// 纯字典序会把十号步骤挤到二号前面，模型照着列表操作就会做错顺序。
    /// </summary>
    private static readonly StringComparer EntryNameComparer =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering);

    [AgentTool(
        "fs_native_list_dir",
        "List direct children of a directory inside the local native workspace " +
        "(dependency and build folders such as node_modules/.git/dist are hidden). " +
        "Use \"/\" for the workspace root.")]
    public async Task<AgentToolResult> ListDirectoryAsync(
        ListDirectoryArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var workspace = ToolSupport.ResolveWorkspace(context);
        var path = VirtualPath.Normalize(args.Path);
        var limit = ToolSupport.PositiveInt(
            context.Number("maxListedEntries"), FsNativeMetadata.DefaultMaxListedEntries);

        context.Logger.LogInformation("list_dir {Path}", path);

        // 全是同步 IO，但保持 async 签名：这个工具以后要支持 CT 取消大目录枚举时不用改契约
        var all = await Task.Run(() => workspace.ReadEntries(path), cancellationToken).ConfigureAwait(false);
        var visible = all.Where(entry => !IgnoredNames.IsIgnored(entry.Name)).ToArray();

        if (visible.Length == 0)
        {
            return AgentToolResult.Text($"{path} is empty.");
        }

        var shown = visible
            .OrderBy(entry => entry.IsDirectory ? 0 : 1)
            .ThenBy(entry => entry.Name, EntryNameComparer)
            .Take(limit)
            .Select(entry => entry.IsDirectory ? $"{entry.Name}/" : entry.Name)
            .ToArray();

        var hidden = visible.Length - shown.Length;
        var skipped = all.Count - visible.Length;

        var footer = string.Concat(
            hidden > 0 ? $"\n… {hidden} more entries not listed" : string.Empty,
            skipped > 0 ? $"\n… {skipped} dependency/build entries hidden" : string.Empty);

        var header = $"{path} ({visible.Length} {(visible.Length == 1 ? "entry" : "entries")})";
        return AgentToolResult.Text($"{header}\n{string.Join('\n', shown)}{footer}");
    }
}
