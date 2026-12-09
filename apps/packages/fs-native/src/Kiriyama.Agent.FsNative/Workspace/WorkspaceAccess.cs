using Kiriyama.Agent.NativeToolSdk;

namespace Kiriyama.Agent.FsNative.Workspace;

/// <summary>目录里的一项，名字与「是不是目录」一次枚举就拿到。</summary>
internal readonly record struct WorkspaceEntry(string Name, bool IsDirectory);

/// <summary>
/// 工作区视图。所有方法吃虚拟路径（<c>/src/main.ts</c>），落地前统一过 <see cref="VirtualPath"/>。
///
/// 与 fs-node 的差别只在下沉位置：那边是 <c>FileSystem</c> 端口 + <c>operations.ts</c> 两层，
/// 因为浏览器要能在 OPFS 与 node 之间换实现；这里只有一种实现，再抽一层接口就是空转。
/// 语义（覆盖写要求父目录存在、删根拒绝、删除递归清空）逐条对齐，上层拿到的错误信息也一样。
/// </summary>
internal sealed class WorkspaceAccess
{
    private static readonly System.Text.Encoding Utf8 = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _root;

    public WorkspaceAccess(string root) => _root = Path.GetFullPath(root);

    public string Root => _root;

    public string Resolve(string? virtualPath) => VirtualPath.Resolve(_root, virtualPath);

    public bool Exists(string? virtualPath)
    {
        var full = Resolve(virtualPath);
        return File.Exists(full) || Directory.Exists(full);
    }

    public bool IsDirectory(string? virtualPath) => Directory.Exists(Resolve(virtualPath));

    /// <summary>列直接子项。不排序、不过滤 —— 那是工具视图该做的决定。</summary>
    public IReadOnlyList<WorkspaceEntry> ReadEntries(string? virtualPath)
    {
        var path = VirtualPath.Normalize(virtualPath);
        var full = Resolve(path);

        if (File.Exists(full))
        {
            throw new AgentToolException($"这不是目录：{path}");
        }

        if (!Directory.Exists(full))
        {
            throw new AgentToolException($"不存在：{path}");
        }

        try
        {
            var entries = new List<WorkspaceEntry>();
            // 一次枚举拿到名字与类型，和 fs-node 的 readdir({ withFileTypes: true }) 同一个理由：
            // 逐项 stat 在大目录上会把一次工具调用拖成几万个 syscall
            foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos())
            {
                entries.Add(new WorkspaceEntry(entry.Name, entry is DirectoryInfo));
            }

            return entries;
        }
        catch (Exception ex) when (ex is not AgentToolException)
        {
            throw Translate(ex, path);
        }
    }

    public string ReadText(string? virtualPath)
    {
        var path = VirtualPath.Normalize(virtualPath);
        var full = Resolve(path);

        if (Directory.Exists(full))
        {
            throw new AgentToolException($"这是个目录：{path}");
        }

        if (!File.Exists(full))
        {
            throw new AgentToolException($"不存在：{path}");
        }

        try
        {
            return File.ReadAllText(full, Utf8);
        }
        catch (Exception ex) when (ex is not AgentToolException)
        {
            throw Translate(ex, path);
        }
    }

    /// <summary>读一份「改动前的内容」给 diff 用；不存在或读不动就当作空串，不要因此让整次写入失败。</summary>
    public string ReadTextOrEmpty(string? virtualPath)
    {
        try
        {
            return Exists(virtualPath) && !IsDirectory(virtualPath) ? ReadText(virtualPath) : string.Empty;
        }
        catch (Exception)
        {
            // 二进制、编码不认识、权限不够：都不该阻止一次写入，diff 只是附加信息
            return string.Empty;
        }
    }

    /// <summary>覆盖写。父目录不存在时直接失败，避免一次笔误悄悄造出一串空目录（与 fs-node 同一约定）。</summary>
    public void WriteText(string? virtualPath, string content)
    {
        var path = VirtualPath.Normalize(virtualPath);

        if (VirtualPath.IsRoot(path))
        {
            throw new AgentToolException("不能把根目录当文件写");
        }

        var parent = VirtualPath.Parent(path);
        if (!IsDirectory(parent))
        {
            throw new AgentToolException($"父目录不存在：{parent}");
        }

        var full = Resolve(path);

        try
        {
            File.WriteAllText(full, content, Utf8);
        }
        catch (Exception ex) when (ex is not AgentToolException)
        {
            throw Translate(ex, path);
        }
    }

    /// <summary>建目录（含缺失父级）。已存在不算错误：工具描述承诺的就是「准备好这个目录」。</summary>
    public void CreateDirectory(string? virtualPath)
    {
        var path = VirtualPath.Normalize(virtualPath);
        if (VirtualPath.IsRoot(path)) return;

        try
        {
            Directory.CreateDirectory(Resolve(path));
        }
        catch (Exception ex) when (ex is not AgentToolException)
        {
            throw Translate(ex, path);
        }
    }

    /// <summary>递归删除文件或目录。删根一律拒绝。</summary>
    public void DeleteEntry(string? virtualPath)
    {
        var path = VirtualPath.Normalize(virtualPath);

        if (VirtualPath.IsRoot(path))
        {
            throw new AgentToolException("不能删除根目录");
        }

        var full = Resolve(path);

        if (Directory.Exists(full))
        {
            try
            {
                Directory.Delete(full, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is not AgentToolException)
            {
                throw Translate(ex, path);
            }
        }

        if (!File.Exists(full))
        {
            throw new AgentToolException($"不存在：{path}");
        }

        try
        {
            File.Delete(full);
        }
        catch (Exception ex) when (ex is not AgentToolException)
        {
            throw Translate(ex, path);
        }
    }

    /// <summary>
    /// 把 <c>System.IO</c> 的异常折成人话。
    ///
    /// 和 fs-node 的 errno 表同一个目的：业务侧只按「人能不能看懂」来读错误，
    /// <c>UnauthorizedAccessException</c> 这种名字漏给模型没有任意义。
    /// </summary>
    private static AgentToolException Translate(Exception ex, string path) => ex switch
    {
        UnauthorizedAccessException => new AgentToolException($"没有权限访问：{path}", ex),
        DirectoryNotFoundException => new AgentToolException($"不存在：{path}", ex),
        FileNotFoundException => new AgentToolException($"不存在：{path}", ex),
        PathTooLongException => new AgentToolException($"路径过长：{path}", ex),
        IOException io => new AgentToolException($"操作失败（{path}）：{io.Message}", ex),
        _ => new AgentToolException($"操作失败（{path}）：{ex.Message}", ex),
    };
}
