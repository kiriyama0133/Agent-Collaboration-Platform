using System;
using System.Collections.Generic;

namespace Kiriyama.AgentDesktop.Permissions;

/// <summary>
/// 宿主暴露给微应用的受控能力。
///
/// 每个值对应 manifest 里 <c>permissions</c> 数组中的一个字符串——这是**声明**，
/// 不是授权。声明只说明「这个应用可能会用到」，真正能否调用由
/// <see cref="PermissionService"/> 在每次敏感操作时逐条确认。
/// </summary>
public enum PermissionKind
{
    /// <summary>调用宿主安装的原生工具插件。</summary>
    PluginInvoke,

    /// <summary>读写自己的私有存储（<c>app-data/&lt;appId&gt;/</c>）。</summary>
    StoragePrivate,

    /// <summary>弹出原生文件/目录选择框。</summary>
    DialogOpen,

    /// <summary>写系统剪贴板。</summary>
    Clipboard,

    /// <summary>用系统默认程序打开外部链接。</summary>
    ShellOpenExternal,
}

public static class PermissionKinds
{
    private static readonly Dictionary<string, PermissionKind> ByTag = new(StringComparer.Ordinal)
    {
        ["plugin:invoke"] = PermissionKind.PluginInvoke,
        ["storage:private"] = PermissionKind.StoragePrivate,
        ["dialog:open"] = PermissionKind.DialogOpen,
        ["clipboard"] = PermissionKind.Clipboard,
        ["shell:open-external"] = PermissionKind.ShellOpenExternal,
    };

    public static string ToTag(this PermissionKind kind) => kind switch
    {
        PermissionKind.PluginInvoke => "plugin:invoke",
        PermissionKind.StoragePrivate => "storage:private",
        PermissionKind.DialogOpen => "dialog:open",
        PermissionKind.Clipboard => "clipboard",
        PermissionKind.ShellOpenExternal => "shell:open-external",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未登记的权限"),
    };

    /// <summary>给用户看的名字。出现在确认框里，不能直接摊开写英文 tag。</summary>
    public static string ToDisplayName(this PermissionKind kind) => kind switch
    {
        PermissionKind.PluginInvoke => "调用本机工具",
        PermissionKind.StoragePrivate => "读写自己的私有数据",
        PermissionKind.DialogOpen => "选择本机文件或文件夹",
        PermissionKind.Clipboard => "访问剪贴板",
        PermissionKind.ShellOpenExternal => "打开外部链接",
        _ => kind.ToString(),
    };

    public static bool TryParse(string? tag, out PermissionKind kind)
    {
        if (tag is not null && ByTag.TryGetValue(tag, out kind)) return true;

        kind = default;
        return false;
    }

    /// <summary>把 manifest 里的字符串数组翻译成枚举，无法识别的直接丢弃（向前兼容）。</summary>
    public static PermissionKind[] ParseAll(IEnumerable<string>? tags)
    {
        if (tags is null) return [];

        var result = new List<PermissionKind>();
        foreach (var tag in tags)
        {
            if (TryParse(tag, out var kind)) result.Add(kind);
        }

        return [.. result];
    }
}
