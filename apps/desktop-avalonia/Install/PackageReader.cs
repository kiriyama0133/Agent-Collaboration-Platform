using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 一个「可安装包」的落点。
///
/// 目录包直接指向原目录；压缩包先解到暂存区。调用方拿到 <see cref="Root"/> 之后
/// 只做读取，安装完成后 <see cref="DisposeAsync"/> 负责把暂存区删干净。
/// </summary>
public sealed class PackageLayout : IAsyncDisposable
{
    public string Root { get; }

    public bool IsTemporary { get; }

    public PackageLayout(string root, bool isTemporary)
    {
        Root = root;
        IsTemporary = isTemporary;
    }

    public ValueTask DisposeAsync()
    {
        if (!IsTemporary) return ValueTask.CompletedTask;

        try
        {
            // 暂存区可能是目录（上传的一组文件），也可能是单个 .zip（上传的压缩包）
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
            else if (File.Exists(Root)) File.Delete(Root);
        }
        catch (IOException)
        {
            // 暂存区删不掉不影响安装结果，下次启动会覆盖同名目录
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// 从「用户拖进来的东西」得到一个可读的包目录。
///
/// 只认两种输入：**目录**和 **.zip**。这不是偷懒——安装包的来源本来就这两种，
/// 多支持一种格式（tar、7z、msi）就多一套解包器和一堆边界情况，
/// 而收益只是「用户少按一次压缩」。
/// </summary>
public static class PackageReader
{
    public const string ZipExtension = ".zip";

    public static async Task<PackageLayout> OpenAsync(
        string sourcePath,
        string stagingRoot,
        string label,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new InstallException("没有拿到安装包的本地路径。");
        }

        var trimmed = sourcePath.Trim();

        if (Directory.Exists(trimmed))
        {
            return new PackageLayout(Path.GetFullPath(trimmed), isTemporary: false);
        }

        if (!File.Exists(trimmed))
        {
            throw new InstallException($"路径不存在或无法访问：{trimmed}");
        }

        if (!string.Equals(Path.GetExtension(trimmed), ZipExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw new InstallException("不支持的文件格式：请拖入 .zip 压缩包，或包含清单文件的文件夹。");
        }

        Directory.CreateDirectory(stagingRoot);
        var destination = Path.Combine(stagingRoot, $"{label}-{Guid.NewGuid():N}");

        try
        {
            await ExtractZipAsync(trimmed, destination, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            throw new InstallException($"压缩包已损坏或不是有效的 zip：{ex.Message}");
        }

        return new PackageLayout(destination, isTemporary: true);
    }

    /// <summary>
    /// 解包并逐条校验落地路径。
    ///
    /// 不能用 <c>ZipFile.ExtractToDirectory</c>：它对条目名里的 <c>..</c> 不做拦截，
    /// 一个构造过的压缩包可以把文件写到安装目录之外（zip-slip）。这里自己拼路径、
    /// 自己验证前缀，宁可多写十行。
    /// </summary>
    private static async Task ExtractZipAsync(string zipPath, string destination, CancellationToken ct)
    {
        var fullDestination = Path.GetFullPath(destination);
        var prefix = fullDestination.EndsWith(Path.DirectorySeparatorChar)
            ? fullDestination
            : fullDestination + Path.DirectorySeparatorChar;

        Directory.CreateDirectory(fullDestination);

        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();

            // 目录条目以 / 结尾，且没有内容可写
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;

            var target = Path.GetFullPath(Path.Combine(fullDestination, entry.FullName));

            if (!target.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new InstallException($"压缩包含有不安全的条目路径：{entry.FullName}");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            await using var source = entry.Open();
            await using var file = File.Create(target);
            await source.CopyToAsync(file, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 找清单文件所在目录。
    ///
    /// 两种常见打包方式都得认：直接把文件铺在压缩包根目录，或者外面套一层
    /// <c>my-app-1.0.0/</c>。只往下一层找，不递归——递归会让「包里恰好有多个清单」
    /// 变成一道玄学选择题，而明确只找一层时，用户会知道该怎么改包。
    /// </summary>
    public static string? ResolveManifestRoot(string scanRoot, string manifestFileName)
    {
        if (File.Exists(Path.Combine(scanRoot, manifestFileName))) return scanRoot;

        var children = Directory.GetDirectories(scanRoot);
        foreach (var child in children)
        {
            if (File.Exists(Path.Combine(child, manifestFileName))) return child;
        }

        return null;
    }
}

/// <summary>
/// 安装流程的可预期失败。
///
/// 与「程序出 bug」区分开：这类错误的文案是直接给用户看的，会被原样塞进
/// <c>{ ok: false, error }</c>，所以每条都要说清楚「哪里不对、该怎么办」。
/// </summary>
public sealed class InstallException : Exception
{
    public InstallException(string message) : base(message)
    {
    }
}
