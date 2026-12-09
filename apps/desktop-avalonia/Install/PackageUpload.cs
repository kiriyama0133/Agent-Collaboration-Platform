using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 渲染进程送上来的一个文件条目：<see cref="Path"/> 是包内相对路径，<see cref="Base64"/> 是内容。
/// </summary>
public sealed class PackageUploadEntry
{
    public string? Path { get; init; }

    public string? Base64 { get; init; }
}

/// <summary>
/// 渲染进程送上来的一整包。
/// </summary>
public sealed class PackageUploadRequest
{
    /// <summary>用户拖入的名字，只用于日志与暂存目录命名，不参与安全判断。</summary>
    public string? Name { get; init; }

    public List<PackageUploadEntry>? Entries { get; init; }
}

/// <summary>
/// 把「网页里读到的字节」还原成安装器认识的那个东西：一个目录，或一个 .zip。
///
/// 为什么需要这条路：WebView 里的 <c>File</c> 不携带路径。WebKitGTK 没有 Electron
/// <c>webUtils.getPathForFile</c> 的等价物，原生的 <c>drop</c> 事件又到不了 Avalonia
/// （WebView 是独立原生子窗口，GTK 的拖放落点给了它自己）。渲染侧能拿到内容的只有
/// <c>File</c> 本身，所以只能把内容端上来，在宿主侧落成一个临时目录再交给安装器。
///
/// 这不是「兜底路径」而是**主路径之一**：拖文件夹时连 URI 都不一定拿得到，
/// 只有递归读目录内容这条路在所有平台上都成立。
/// </summary>
public static class PackageUpload
{
    /// <summary>条目数上限。目录包里几个 dll 很正常，但一万个文件不可能是手滑拖进来的包。</summary>
    public const int MaxEntries = 8192;

    /// <summary>总字节上限。超过这个体积说明用户该用磁盘路径或 zip，而不是走内容上传。</summary>
    public const long MaxTotalBytes = 96L * 1024 * 1024;

    /// <summary>
    /// 落盘并返回一个可安装的 <see cref="PackageLayout"/>。
    ///
    /// 单条 <c>.zip</c> 直接落成文件（安装器自己解包，顺便复用它的 zip-slip 校验）；
    /// 其余情况落成目录，包内相对路径原样保留。
    /// </summary>
    public static async Task<PackageLayout> StageAsync(
        string stagingRoot,
        PackageUploadRequest request,
        CancellationToken ct = default)
    {
        var entries = request.Entries;
        if (entries is null || entries.Count == 0)
        {
            throw new InstallException("拖入的内容是空的：没有读到任何文件。");
        }

        if (entries.Count > MaxEntries)
        {
            throw new InstallException($"包内文件过多（{entries.Count} 个），上限 {MaxEntries} 个。");
        }

        Directory.CreateDirectory(stagingRoot);

        if (entries.Count == 1 && IsZip(entries[0].Path))
        {
            var zipPath = Path.Combine(stagingRoot, $"upload-{Guid.NewGuid():N}.zip");

            try
            {
                await File.WriteAllBytesAsync(zipPath, Decode(entries[0], "压缩包"), ct).ConfigureAwait(false);
            }
            catch
            {
                TryDelete(zipPath);
                throw;
            }

            return new PackageLayout(zipPath, isTemporary: true);
        }

        var root = Path.Combine(stagingRoot, $"upload-{Guid.NewGuid():N}");
        var prefix = root + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);

        long total = 0;

        try
        {
            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();

                var relative = Normalize(entry.Path);
                var target = Path.GetFullPath(Path.Combine(root, relative));

                // 和 PackageReader 里解 zip 的校验同一条规矩：包内路径只能往暂存区里面走。
                if (!target.StartsWith(prefix, StringComparison.Ordinal))
                {
                    throw new InstallException($"包内含有不安全的条目路径：{entry.Path}");
                }

                var bytes = Decode(entry, relative);
                total += bytes.Length;

                if (total > MaxTotalBytes)
                {
                    throw new InstallException(
                        $"包体积超过 {MaxTotalBytes / 1024 / 1024} MB：请改用 .zip，或把文件夹放在磁盘上再拖入。");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, bytes, ct).ConfigureAwait(false);
            }
        }
        catch
        {
            // 半成品暂存区必须当场删掉：它不会被任何账本引用，留着只是垃圾
            TryDelete(root);
            throw;
        }

        return new PackageLayout(root, isTemporary: true);
    }

    private static bool IsZip(string? path) =>
        path is not null && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 归一化包内相对路径。
    ///
    /// 浏览器给的路径是 <c>a/b/c.txt</c>，Windows 上可能是反斜杠，绝对路径和盘符则
    /// 一定是构造出来的——这里全部拒掉，不试图「修正」它。
    /// </summary>
    private static string Normalize(string? raw)
    {
        var path = (raw ?? "").Replace('\\', '/').TrimStart('/');

        if (path.Length == 0)
        {
            throw new InstallException("包内条目缺少路径。");
        }

        if (path.Contains(':'))
        {
            throw new InstallException($"包内条目不能包含盘符或冒号：{raw}");
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (segment is "." or "..")
            {
                throw new InstallException($"包内条目不能包含上跳路径：{raw}");
            }
        }

        return string.Join(Path.DirectorySeparatorChar, segments);
    }

    private static byte[] Decode(PackageUploadEntry entry, string label)
    {
        var base64 = entry.Base64;
        if (string.IsNullOrEmpty(base64))
        {
            throw new InstallException($"条目「{label}」没有内容。");
        }

        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw new InstallException($"条目「{label}」的内容不是有效的 base64（传输过程被截断？）。");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // 半成品删不掉不影响正确性：它不会被账本引用，下次也不会被复用
        }
    }
}
