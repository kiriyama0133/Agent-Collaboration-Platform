using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Bridge;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 文件系统宿主。承接 Electron 侧 <c>@agent/fs-node</c> 的全部职责，但实现换成纯 .NET。
///
/// 协议本身是从 <c>@agent/fs/bridge</c> 原样带过来的：虚拟路径一律以 <c>/</c> 开头，
/// 真实位置由 <c>scope</c> 决定（<c>app</c> → 数据根，<c>project</c> → 项目目录）。
/// 渲染进程永远拿不到真实磁盘路径——它只会看到自己请求时写下的虚拟路径。
/// </summary>
public sealed class FileSystemHost
{
    private readonly AppPaths _paths;
    private readonly ProjectStore _projects;

    public FileSystemHost(AppPaths paths, ProjectStore projects)
    {
        _paths = paths;
        _projects = projects;
    }

    public async Task<BridgeOutcome> HandleAsync(FsRequestDto request)
    {
        try
        {
            var root = await ResolveRootAsync(request.Scope);
            var method = request.Method ?? "";

            return method switch
            {
                "readdir" => BridgeOutcome.Success(ReadDir(root, request.TargetPath)),
                "readdirEntries" => BridgeOutcome.Success(ReadDirEntries(root, request.TargetPath)),
                "isDir" => BridgeOutcome.Success(Directory.Exists(Resolve(root, request.TargetPath, "isDir"))),
                "exists" => BridgeOutcome.Success(Exists(root, request.TargetPath)),
                "readText" => BridgeOutcome.Success(ReadText(root, request.TargetPath)),
                "writeText" => WriteText(root, request.TargetPath, request.Content),
                "mkdir" => MakeDirectory(root, request.TargetPath),
                "rename" => Rename(root, request.FromPath, request.ToPath),
                "unlink" => DeleteFile(root, request.TargetPath),
                "rmdir" => DeleteDirectory(root, request.TargetPath),
                _ => BridgeOutcome.Failure("unknown", $"未知的文件系统方法：{method}"),
            };
        }
        catch (HostException ex)
        {
            return BridgeOutcome.Failure(ex.Code, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return BridgeOutcome.Failure("permission_denied", ex.Message);
        }
        catch (DirectoryNotFoundException ex)
        {
            return BridgeOutcome.Failure("not_found", ex.Message);
        }
        catch (FileNotFoundException ex)
        {
            return BridgeOutcome.Failure("not_found", ex.Message);
        }
        catch (IOException ex)
        {
            // 目录非空、目标已存在这类都从这里出来；code 具体化留给调用方看 message
            return BridgeOutcome.Failure(ClassifyIo(ex), ex.Message);
        }
        catch (Exception ex)
        {
            return BridgeOutcome.Failure("unknown", ex.Message);
        }
    }

    /// <summary>
    /// 解析请求作用域的物理根。
    /// <c>project</c> 查不到目录时抛 <c>not_found</c>——契约里对应用 <c>no_active_project</c>，
    /// 但「项目记录还在、目录被删」是更常见的情况，交给前端按 code 提示更准确。
    /// </summary>
    private async Task<string> ResolveRootAsync(FsScopeDto? scope)
    {
        var kind = scope?.Kind ?? "app";
        if (kind == "app")
        {
            Directory.CreateDirectory(_paths.Workspace);
            return _paths.Workspace;
        }

        if (kind == "project")
        {
            if (string.IsNullOrWhiteSpace(scope?.Id))
            {
                throw HostException.NoActiveProject("请求未携带项目 ID");
            }

            var directory = await _projects.ResolveDirectoryAsync(scope.Id);
            if (string.IsNullOrEmpty(directory))
            {
                throw HostException.NotFound($"项目不存在或目录已被移除：{scope.Id}");
            }

            if (!Directory.Exists(directory))
            {
                throw HostException.NotFound($"项目目录不存在：{directory}");
            }

            return directory;
        }

        throw HostException.InvalidPath($"未知的作用域类型：{kind}");
    }

    /// <summary>
    /// 虚拟路径 → 真实路径，并做两道越界检查。
    ///
    /// 第一道是字符串前缀比较（挡 <c>../../etc/passwd</c>）；第二道把所有符号链接解开后再比一次——
    /// 否则目录里放一个指向 <c>~/.ssh</c> 的软链，拼出来的字符串仍在 root 内，
    /// 而真实文件在外面，光靠前缀比较拦不住。
    /// </summary>
    private static string Resolve(string root, string? virtualPath, string operation)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var relative = (virtualPath ?? "").Replace('\\', '/').TrimStart('/');
        var combined = Path.GetFullPath(Path.Combine(rootFull, relative));

        if (!IsInside(rootFull, combined))
        {
            throw HostException.InvalidPath($"{operation} 拒绝越界路径：{virtualPath}");
        }

        var realRoot = RealPath(rootFull);
        var realTarget = RealPath(combined);
        if (!IsInside(realRoot, realTarget))
        {
            throw HostException.InvalidPath($"{operation} 拒绝经符号链接逃逸的路径：{virtualPath}");
        }

        return combined;
    }

    private static bool IsInside(string root, string candidate)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var normalized = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);

        if (string.Equals(normalized, normalizedRoot, StringComparison.Ordinal)) return true;

        return normalized.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>
    /// 逐段解析符号链接，得到真实路径。对尚不存在的尾巴直接拼回去——
    /// <c>writeText</c> 要创建的文件本来就不存在，不能因此拒绝。
    /// </summary>
    private static string RealPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? Path.DirectorySeparatorChar.ToString();
        var segments = full[root.Length..].Split(
            Path.DirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries);

        var current = root;

        foreach (var segment in segments)
        {
            current = Path.Combine(current, segment);

            FileSystemInfo info = Directory.Exists(current)
                ? new DirectoryInfo(current)
                : new FileInfo(current);

            if (!info.Exists)
            {
                // 剩下的层级还没被创建，再解析也解析不出东西
                return current;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is not null)
            {
                current = Path.GetFullPath(target.FullName);
            }
        }

        return current;
    }

    private static string[] ReadDir(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "readdir");
        if (!Directory.Exists(full))
        {
            throw HostException.NotFound($"目录不存在：{virtualPath}");
        }

        return Directory.EnumerateFileSystemEntries(full)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// 名字与类型一起返回。这是遍历目录唯一该走的入口：一次往返拿全，
    /// 而 <c>readdir</c> + 每个子项一次 <c>isDir</c> 是 N+1 次跨进程调用。
    /// </summary>
    private static object[] ReadDirEntries(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "readdirEntries");
        if (!Directory.Exists(full))
        {
            throw HostException.NotFound($"目录不存在：{virtualPath}");
        }

        return Directory.EnumerateFileSystemEntries(full)
            .Select(entry => new
            {
                name = Path.GetFileName(entry),
                type = Directory.Exists(entry) ? "directory" : "file",
            })
            .ToArray();
    }

    private static bool Exists(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "exists");
        return File.Exists(full) || Directory.Exists(full);
    }

    private static string ReadText(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "readText");
        if (!File.Exists(full))
        {
            throw HostException.NotFound($"文件不存在：{virtualPath}");
        }

        return File.ReadAllText(full);
    }

    private static BridgeOutcome WriteText(string root, string? virtualPath, string? content)
    {
        var full = Resolve(root, virtualPath, "writeText");
        File.WriteAllText(full, content ?? "");
        return BridgeOutcome.Success(null);
    }

    private static BridgeOutcome MakeDirectory(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "mkdir");
        if (Directory.Exists(full)) return BridgeOutcome.Success(null);

        var parent = Path.GetDirectoryName(full);
        if (parent is null || !Directory.Exists(parent))
        {
            // 契约：mkdir 只建单层，父目录必须已存在。自动补父目录会让上层的错误被吞掉。
            throw HostException.NotFound($"父目录不存在：{virtualPath}");
        }

        Directory.CreateDirectory(full);
        return BridgeOutcome.Success(null);
    }

    private static BridgeOutcome Rename(string root, string? from, string? to)
    {
        var source = Resolve(root, from, "rename");
        var destination = Resolve(root, to, "rename");

        if (Directory.Exists(source))
        {
            if (Directory.Exists(destination))
            {
                throw HostException.AlreadyExists($"目标目录已存在：{to}");
            }

            Directory.Move(source, destination);
            return BridgeOutcome.Success(null);
        }

        if (!File.Exists(source))
        {
            throw HostException.NotFound($"源路径不存在：{from}");
        }

        if (File.Exists(destination))
        {
            throw HostException.AlreadyExists($"目标文件已存在：{to}");
        }

        File.Move(source, destination);
        return BridgeOutcome.Success(null);
    }

    private static BridgeOutcome DeleteFile(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "unlink");

        if (Directory.Exists(full))
        {
            throw new HostException("not_a_file", $"目标是目录，请用 rmdir：{virtualPath}");
        }

        if (!File.Exists(full))
        {
            throw HostException.NotFound($"文件不存在：{virtualPath}");
        }

        File.Delete(full);
        return BridgeOutcome.Success(null);
    }

    private static BridgeOutcome DeleteDirectory(string root, string? virtualPath)
    {
        var full = Resolve(root, virtualPath, "rmdir");

        if (!Directory.Exists(full))
        {
            throw HostException.NotFound($"目录不存在：{virtualPath}");
        }

        // 递归清空由上层 removeEntry 逐层完成，这里非空就报错，避免一次调用不可逆地删掉整棵树
        if (Directory.EnumerateFileSystemEntries(full).Any())
        {
            throw new HostException("not_empty", $"目录非空：{virtualPath}");
        }

        Directory.Delete(full);
        return BridgeOutcome.Success(null);
    }

    private static string ClassifyIo(IOException ex)
    {
        var message = ex.Message;

        if (message.Contains("not empty", StringComparison.OrdinalIgnoreCase))
        {
            return "not_empty";
        }

        if (message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
        {
            return "already_exists";
        }

        if (message.Contains("No such file", StringComparison.OrdinalIgnoreCase))
        {
            return "not_found";
        }

        return "unknown";
    }
}
