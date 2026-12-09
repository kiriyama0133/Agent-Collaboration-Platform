using Kiriyama.Agent.NativeToolSdk;

namespace Kiriyama.Agent.FsNative.Workspace;

/// <summary>
/// 虚拟路径：工作区里的绝对路径，形如 <c>/src/main.ts</c>。
///
/// 与 fs-node 的 <c>paths.ts</c> 是同一条规则：归一化时 <c>..</c> 与 <c>.</c> 一律**拒绝**而不是解析。
/// 这里没有符号链接语义要兼容，出现 <c>..</c> 只可能是调用方拼错了；
/// 静默解析会把一次越界访问粉饰成「能跑，但写到了别的地方」，那是最难查的一类事故。
/// </summary>
internal static class VirtualPath
{
    private static readonly char[] InvalidNameChars = ['\\', '\0'];

    /// <summary>归一成 <c>/a/b</c>：补前导斜杠、压掉重复与尾部斜杠。</summary>
    public static string Normalize(string? input)
    {
        var trimmed = (input ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "/";

        var segments = new List<string>();
        foreach (var segment in trimmed.Split('/'))
        {
            if (segment.Length == 0) continue;

            if (segment is "." or "..")
            {
                throw new AgentToolException($"路径不能包含 \"{segment}\"：{input}");
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? "/" : $"/{string.Join('/', segments)}";
    }

    /// <summary>
    /// 把虚拟路径落到工作区根下。这里是**唯一**的越界检查点：
    /// 参数来自模型，一旦放行 <c>..</c> 或反斜杠，整台机器的磁盘都可读写。
    /// </summary>
    public static string Resolve(string root, string? virtualPath)
    {
        var normalized = Normalize(virtualPath);

        // normalize 只按 `/` 切分，段里的 `\` 会被 Windows 当成分隔符：`/a\..\b` 会跑出 root。
        // 冒号用于盘符与 NTFS 备用数据流，Windows 文件名本身也不允许，一并拒掉。
        if (normalized.IndexOfAny(InvalidNameChars) >= 0 ||
            (OperatingSystem.IsWindows() && normalized.Contains(':')))
        {
            throw new AgentToolException($"路径包含非法字符：{virtualPath}");
        }

        if (normalized == "/") return root;

        var target = Path.Combine(root, normalized.TrimStart('/'));
        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;

        if (!target.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new AgentToolException($"路径越界：{virtualPath}");
        }

        return target;
    }

    /// <summary>父目录的虚拟路径。根目录的父目录还是根目录。</summary>
    public static string Parent(string normalizedPath)
    {
        if (normalizedPath == "/") return "/";

        var index = normalizedPath.LastIndexOf('/');
        return index <= 0 ? "/" : normalizedPath[..index];
    }

    public static bool IsRoot(string normalizedPath) => normalizedPath == "/";
}
