namespace Kiriyama.Agent.FsNative.Workspace;

/// <summary>
/// 列目录时被剪掉的目录/文件名。列表来自 fs-node 的 <c>ignore.ts</c>，只多了一个 <c>bin</c>：
/// 这个插件面向的是 .NET 工程，<c>obj/</c> 与 <c>bin/</c> 总是成对出现，只剪一半没有意义。
///
/// 桌面项目的根是用户自己选的真实目录，一旦选到带 <c>node_modules</c> 的工程，
/// 「把整个项目列出来」就是几万个条目：既撑爆模型的上下文，也让这次工具调用毫无信息量。
/// 树和工具列表是给人看的视图，不是磁盘镜像。
///
/// 只影响「列出来」，不影响「访问」：显式 <c>read_file('/node_modules/x/index.d.ts')</c>
/// 照样能读，这一层不做任何过滤——否则依赖目录里的文件就永远读不到了。
/// </summary>
internal static class IgnoredNames
{
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    {
        // 依赖
        "node_modules",
        "bower_components",
        "vendor",
        // 版本控制
        ".git",
        ".hg",
        ".svn",
        // 构建产物与缓存
        "dist",
        "build",
        "out",
        "obj",
        "target",
        ".next",
        ".nuxt",
        ".output",
        ".svelte-kit",
        ".turbo",
        ".cache",
        ".parcel-cache",
        ".vite",
        ".rollup.cache",
        "bin",
        // 测试与覆盖率
        "coverage",
        ".nyc_output",
        // 语言运行时
        "__pycache__",
        ".venv",
        "venv",
        ".pytest_cache",
        ".mypy_cache",
        ".gradle",
        // 编辑器/系统
        ".idea",
        ".vs",
        ".DS_Store",
        "Thumbs.db",
    };

    public static bool IsIgnored(string name) => Ignored.Contains(name);
}
