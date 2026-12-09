using Kiriyama.Agent.NativeToolSdk;
using Kiriyama.Agent.FsNative.Workspace;

// 命名空间必须与 FsNativePlugin.cs 完全一致：partial 类跨命名空间会变成两个独立的类，
// 编译期不报错，运行时找不到任何工具。
namespace Kiriyama.Agent.FsNative;

/// <summary>
/// 工具之间的公共小动作：定位工作区、解析配置里的数字、数行数/出现次数、截断。
///
/// 抽出来是因为这四件事在六个工具里重复出现，而它们各自的「正确做法」都有个容易忘的细节
/// （截断不能切坏代理对、行数按 \n 数而不是按 ReadLine、配置里的数字可能是字符串）。
/// </summary>
internal static class ToolSupport
{
    /// <summary>
    /// 工作区根目录：宿主给的项目路径优先，其次是用户在设置里填的 rootDir。
    ///
    /// 两个都没有时必须报错而不是退回当前目录——桌面壳的工作目录是安装目录，
    /// 静默回退就等于让模型在插件自己的安装目录里翻文件。
    /// </summary>
    public static WorkspaceAccess ResolveWorkspace(AgentToolContext context)
    {
        var candidate = context.WorkspaceDir?.Trim();
        if (string.IsNullOrEmpty(candidate))
        {
            candidate = context.String("rootDir")?.Trim();
        }

        if (string.IsNullOrEmpty(candidate))
        {
            throw new AgentToolException(
                "fs-native 插件未获取到工作区根目录：请打开一个本地项目，或在插件配置中填写 rootDir。");
        }

        return new WorkspaceAccess(candidate);
    }

    /// <summary>配置里的正整数；用户在设置面板填的常常是字符串，<see cref="AgentToolContext.Number"/> 已经一并解析。</summary>
    public static int PositiveInt(double? value, int fallback) =>
        value is > 0 ? (int)Math.Floor(value.Value) : fallback;

    /// <summary>
    /// 行数与 JS 的 <c>split('\n').length</c> 对齐：末尾有换行时也要算出一个空行。
    /// 两边报出来的「N lines」必须一样，否则模型会怀疑自己读错了文件。
    /// </summary>
    public static int LineCount(string text)
    {
        var count = 1;
        foreach (var character in text)
        {
            if (character == '\n') count += 1;
        }

        return count;
    }

    public static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var index = text.IndexOf(needle, StringComparison.Ordinal);
        while (index != -1)
        {
            count += 1;
            index = text.IndexOf(needle, index + needle.Length, StringComparison.Ordinal);
        }

        return count;
    }

    /// <summary>
    /// 按字符截断，但不切开代理对：切在半个 emoji 中间会得到一行乱码，
    /// 模型只会以为文件坏了。
    /// </summary>
    public static string Truncate(string text, int maxChars)
    {
        if (text.Length <= maxChars) return text;
        if (maxChars <= 0) return string.Empty;

        var end = maxChars;
        if (char.IsHighSurrogate(text[end - 1])) end -= 1;

        return text[..end];
    }
}
