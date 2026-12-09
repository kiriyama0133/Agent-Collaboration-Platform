using Kiriyama.Agent.NativeToolSdk;
using Kiriyama.Agent.FsNative.Arguments;
using Kiriyama.Agent.FsNative.Workspace;
using Microsoft.Extensions.Logging;

// 命名空间必须与 FsNativePlugin.cs 完全一致：partial 类跨命名空间会变成两个独立的类，
// 编译期不报错，运行时找不到任何工具。
namespace Kiriyama.Agent.FsNative;

/// <summary>
/// 目录与删除。
///
/// 删除是这套工具里唯一「不可撤销」的动作：不设回收站（跨平台回收站需要额外的原生依赖，
/// 而且插件跑在宿主进程里，出错时用户更希望宿主能停在这一步），
/// 所以文案里一定带上「删了什么」，让宿主与用户都看得见。
/// </summary>
public sealed partial class FsNativePlugin
{
    [AgentTool(
        "fs_native_create_dir",
        "Create a directory (including missing parents) in the local native workspace.")]
    public Task<AgentToolResult> CreateDirectoryAsync(
        CreateDirectoryArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var workspace = ToolSupport.ResolveWorkspace(context);
        var path = VirtualPath.Normalize(args.Path);

        context.Logger.LogInformation("create_dir {Path}", path);

        workspace.CreateDirectory(path);
        return Task.FromResult(AgentToolResult.Text($"Directory {path} is ready."));
    }

    [AgentTool(
        "fs_native_delete_entry",
        "Delete a file or directory recursively in the local native workspace. This cannot be undone.")]
    public Task<AgentToolResult> DeleteEntryAsync(
        DeleteEntryArgs args,
        AgentToolContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var workspace = ToolSupport.ResolveWorkspace(context);
        var path = VirtualPath.Normalize(args.Path);

        context.Logger.LogInformation("delete_entry {Path}", path);

        // 目录没有「改动前的内容」可言；文件则在删除前留一份，宿主才能画 diff、也才能撤销
        var isDirectory = workspace.IsDirectory(path);
        var before = isDirectory ? string.Empty : workspace.ReadTextOrEmpty(path);

        workspace.DeleteEntry(path);

        var result = AgentToolResult.Text($"Deleted {path}.");
        return Task.FromResult(isDirectory ? result : result.WithChange(path, before, string.Empty));
    }
}
