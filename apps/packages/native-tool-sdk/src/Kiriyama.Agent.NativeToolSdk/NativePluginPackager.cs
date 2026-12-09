using System.IO.Compression;
using System.Text;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>要一起打进插件的文件（图标、Skill 文档、模板、词典……）。</summary>
/// <param name="SourcePath">磁盘上的绝对或相对路径。</param>
/// <param name="PackagePath">包内路径，必须用正斜杠、不得越界（如 <c>skills/release/SKILL.md</c>）。</param>
public sealed record NativePackageFile(string SourcePath, string PackagePath);

/// <summary>打包参数。</summary>
public sealed class NativePackageOptions
{
    /// <summary>插件程序集的路径（<c>dotnet build</c> 的产物）。</summary>
    public required string AssemblyPath { get; init; }

    /// <summary>zip 输出目录。</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>输出文件名；缺省 <c>{id}-{version}.zip</c>。</summary>
    public string? PackageFileName { get; init; }

    /// <summary>程序集在包内的目录，缺省 <c>lib</c>。</summary>
    public string AssemblyDirectory { get; init; } = "lib";

    /// <summary>一并打进包的附加文件。</summary>
    public IReadOnlyList<NativePackageFile> Files { get; init; } = [];

    /// <summary>是否带上 <c>.pdb</c>。默认带：宿主出异常时的调用栈没有行号等于不可查。</summary>
    public bool IncludeSymbols { get; init; } = true;
}

/// <summary>打包结果。</summary>
public sealed record NativePackageResult(
    string PackagePath,
    PluginManifestDocument Manifest,
    long Size);

/// <summary>
/// 把插件打成宿主可直接安装的 zip：<c>manifest.json</c> + <c>lib/*.dll</c> + 附加文件。
///
/// 为什么不是 <c>.nupkg</c>：宿主装的是「工具插件」，它和 NuGet 的包语义不同——
/// 这里没有依赖还原、没有 target framework 选择，只有一个要加载的程序集。
/// 用 zip 保持和 npm 侧插件包同一种交付形态，安装器只维护一条解包路径。
/// </summary>
public static class NativePluginPackager
{
    public static async Task<NativePackageResult> PackAsync(
        NativeToolPlugin plugin,
        NativePackageOptions options,
        CancellationToken cancellationToken = default)
    {
        var errors = NativePluginValidator.Validate(plugin.Metadata, plugin.Tools);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "插件未通过自检，未生成包：" + Environment.NewLine + " - " + string.Join(Environment.NewLine + " - ", errors));
        }

        var assemblyPath = Path.GetFullPath(options.AssemblyPath);
        if (!File.Exists(assemblyPath))
        {
            throw new FileNotFoundException($"找不到插件程序集：{assemblyPath}", assemblyPath);
        }

        var assemblyFileName = Path.GetFileName(assemblyPath);
        var assemblyEntry = $"{options.AssemblyDirectory.TrimEnd('/')}/{assemblyFileName}";

        var manifest = plugin.Manifest(assemblyEntry);

        Directory.CreateDirectory(options.OutputDirectory);
        var packagePath = Path.Combine(
            options.OutputDirectory,
            options.PackageFileName ?? $"{plugin.Metadata.Id}-{plugin.Metadata.Version}.zip");

        // 先删再建：ZipArchive 的 Create 模式遇到同名旧包会留下尾部残留，
        // 而且旧的额外条目会混进新包——装出来的东西和清单对不上，排查起来极难
        if (File.Exists(packagePath)) File.Delete(packagePath);

        foreach (var file in options.Files)
        {
            ValidateEntryPath(file.PackagePath);

            if (!File.Exists(file.SourcePath))
            {
                throw new FileNotFoundException($"附加文件不存在：{file.SourcePath}", file.SourcePath);
            }
        }

        long size;

        await using (var stream = new FileStream(packagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

            // 包内同名条目会在解包时互相覆盖，且顺序取决于实现细节——
            // 装出来的插件到底跑了哪一份，事后完全不可复现。这里直接拒绝。
            var entries = new HashSet<string>(StringComparer.Ordinal) { "manifest.json" };

            await WriteEntryAsync(archive, "manifest.json", Encoding.UTF8.GetBytes(manifest.ToJson()), cancellationToken);

            AddFile(archive, assemblyEntry, assemblyPath);
            entries.Add(assemblyEntry);

            if (options.IncludeSymbols)
            {
                var pdb = Path.ChangeExtension(assemblyPath, ".pdb");
                if (File.Exists(pdb))
                {
                    var pdbEntry = Path.ChangeExtension(assemblyEntry, ".pdb");
                    if (!entries.Add(pdbEntry))
                    {
                        throw new InvalidOperationException($"包内条目重复：{pdbEntry}");
                    }

                    AddFile(archive, pdbEntry, pdb);
                }
            }

            foreach (var file in options.Files)
            {
                var entryName = file.PackagePath.Replace('\\', '/');
                if (!entries.Add(entryName))
                {
                    throw new InvalidOperationException($"包内条目重复：{entryName}");
                }

                AddFile(archive, entryName, file.SourcePath);
            }

            // 必须在 archive 释放之后才量长度：zip 的中央目录是在 Dispose 时写进去的，
            // 提前取 Length 会少算最后一段，装包时看到的大小对不上文件系统
        }

        size = new FileInfo(packagePath).Length;

        return new NativePackageResult(packagePath, manifest, size);
    }

    /// <summary>
    /// 只写清单，不打包。给「用 <c>dotnet publish</c> 产出目录、再由 CI 压缩」的流水线用。
    /// </summary>
    public static async Task<string> WriteManifestAsync(
        NativeToolPlugin plugin,
        string assemblyEntry,
        string directory,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(directory);

        var manifest = plugin.Manifest(assemblyEntry);
        var path = Path.Combine(directory, "manifest.json");
        await File.WriteAllTextAsync(path, manifest.ToJson(), cancellationToken);

        return path;
    }

    private static void AddFile(ZipArchive archive, string entryName, string sourcePath)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        entry.LastWriteTime = File.GetLastWriteTimeUtc(sourcePath);

        using var target = entry.Open();
        using var source = File.OpenRead(sourcePath);
        source.CopyTo(target);
    }

    private static async Task WriteEntryAsync(
        ZipArchive archive,
        string entryName,
        byte[] content,
        CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        await using var target = entry.Open();
        await target.WriteAsync(content, cancellationToken);
    }

    private static void ValidateEntryPath(string packagePath)
    {
        var normalised = packagePath.Replace('\\', '/');

        if (string.IsNullOrWhiteSpace(normalised) ||
            normalised.StartsWith('/') ||
            normalised.Contains("../", StringComparison.Ordinal) ||
            normalised.Split('/').Any(segment => segment is "" or "." or ".."))
        {
            // 包内路径越界就是装包时的 zip-slip 入口：宿主虽然也拦，
            // 但作者在打包时就该看到这条错误，而不是装到一半被拒
            throw new InvalidOperationException($"包内路径不合法：{packagePath}");
        }
    }
}
