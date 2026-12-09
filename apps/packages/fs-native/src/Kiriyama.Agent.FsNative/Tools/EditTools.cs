using Kiriyama.Agent.NativeToolSdk;
using Kiriyama.Agent.FsNative.Arguments;
using Kiriyama.Agent.FsNative.Workspace;
using Microsoft.Extensions.Logging;

// 命名空间必须与 FsNativePlugin.cs 完全一致：partial 类跨命名空间会变成两个独立的类，
// 编译期不报错，运行时找不到任何工具。
namespace Kiriyama.Agent.FsNative;

/// <summary>
/// 定点替换。模型最常用的写文件方式是「把这行改掉」，而不是「重写整个文件」——
/// 后者在长文件上既费 token，又容易把没打算改的地方改坏。
/// </summary>
public sealed partial class FsNativePlugin
{
    [AgentTool(
        "fs_native_edit_file",
        "Replace an exact text snippet inside a file in the local native workspace. " +
        "The snippet must match exactly once unless replace_all is true.")]
    public async Task<AgentToolResult> EditFileAsync(
        EditFileArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var workspace = ToolSupport.ResolveWorkspace(context);
        var path = VirtualPath.Normalize(args.Path);
        var replaceAll = args.ReplaceAll == true;

        context.Logger.LogInformation("edit_file {Path}", path);

        var before = workspace.ReadText(path);
        var matches = ToolSupport.CountOccurrences(before, args.OldString);

        if (matches == 0)
        {
            // 报错要指向「你该先读一遍」，而不是只说「找不到」——
            // 模型多半是凭记忆拼的 old_string，给它一个下一步比给它一个结论有用
            throw new AgentToolException(
                $"在 {path} 里找不到 old_string，请先用 fs_native_read_file 确认实际内容。");
        }

        if (matches > 1 && !replaceAll)
        {
            throw new AgentToolException(
                $"old_string 在 {path} 中出现了 {matches} 次，请补充前后文使其唯一或设置 replace_all=true。");
        }

        var after = replaceAll
            ? before.Replace(args.OldString, args.NewString, StringComparison.Ordinal)
            : ReplaceFirst(before, args.OldString, args.NewString);

        if (string.Equals(after, before, StringComparison.Ordinal))
        {
            return AgentToolResult.Text($"{path} 内容未变化。");
        }

        await Task.Run(() => workspace.WriteText(path, after), cancellationToken).ConfigureAwait(false);

        var touched = replaceAll ? matches : 1;
        return AgentToolResult
            .Text($"Replaced {touched} occurrence{(touched == 1 ? string.Empty : "s")} in {path} " +
                  $"({ToolSupport.LineCount(after)} lines).")
            .WithChange(path, before, after);
    }

    /// <summary>
    /// 只替第一处。<c>string.Replace</c> 换全部，<c>Regex</c> 又要转义一次用户输入——
    /// old_string 是字面量，把它当正则就是在替模型猜它想表达什么。
    /// </summary>
    private static string ReplaceFirst(string text, string oldValue, string newValue)
    {
        var index = text.IndexOf(oldValue, StringComparison.Ordinal);
        return index < 0
            ? text
            : string.Concat(text.AsSpan(0, index), newValue, text.AsSpan(index + oldValue.Length));
    }
}
