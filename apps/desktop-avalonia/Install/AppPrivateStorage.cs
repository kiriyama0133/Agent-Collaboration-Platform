using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Host;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 微应用的私有存储：<c>app-data/&lt;appId&gt;/</c>。
///
/// 它和「用户目录」「项目目录」是三种完全不同的东西，所以必须是三个入口：
/// 这里的东西属于某个应用，卸载应用就该消失，别的应用也不该看见。
///
/// 所有路径都由宿主拼接并验证，前端只提供相对路径——一个能自己拼绝对路径的
/// 微应用，等于绕过了整套权限模型。
/// </summary>
public sealed class AppPrivateStorage
{
    private readonly AppPaths _paths;

    public AppPrivateStorage(AppPaths paths) => _paths = paths;

    public async Task<string?> ReadAsync(string appId, string? relativePath, CancellationToken ct = default)
    {
        var file = Resolve(appId, relativePath);
        if (file is null || !File.Exists(file)) return null;

        return await File.ReadAllTextAsync(file, ct).ConfigureAwait(false);
    }

    public async Task WriteAsync(string appId, string? relativePath, string content, CancellationToken ct = default)
    {
        var file = Resolve(appId, relativePath)
            ?? throw new InstallException("私有存储路径不合法");

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, content, ct).ConfigureAwait(false);
    }

    /// <summary>把相对路径折算成 <c>app-data/&lt;appId&gt;</c> 内的绝对路径；越界一律返回 null。</summary>
    private string? Resolve(string appId, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;
        if (string.IsNullOrWhiteSpace(relativePath)) return null;
        if (relativePath.Contains("..", StringComparison.Ordinal)) return null;

        var root = Path.GetFullPath(_paths.AppDataDir(appId));
        var full = Path.GetFullPath(Path.Combine(root, relativePath.TrimStart('/', '\\')));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;

        return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
    }
}
