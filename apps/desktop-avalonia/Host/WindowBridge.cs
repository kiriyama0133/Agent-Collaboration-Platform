using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Kiriyama.AgentDesktop.Style;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 窗口 ↔ 宿主服务之间的双向通道。
///
/// 存在的理由：<see cref="ProjectStore"/>、<see cref="ShellHost"/>、桥接层都需要
/// 「弹个选目录对话框」「把结果送回 WebView」这类能力，而它们全部要在窗口出现**之前**
/// 被依赖注入容器构造出来。用一个可后置绑定的单例把时序拆开：
/// 容器先把它注入给所有人，窗口在 <c>InitializeComponent</c> 之后再 <see cref="Bind"/> 真实实现。
///
/// 没绑定就调用会抛异常——这比静默返回 null 好：那种情况只会发生在上层逻辑写错了，
/// 而「什么都没发生」会让这类 bug 拖到很久以后才被发现。
/// </summary>
public sealed class WindowBridge
{
    private Func<string, Task<string?>>? _pickDirectory;
    private Func<string, Task>? _eval;
    private Func<string, Task>? _push;
    private Func<string, string?>? _resolveDroppedPath;

    public Window? Window { get; private set; }

    /// <summary>
    /// 主题应用器。窗口和顶栏的颜色由 WebView 里的前端决定（它才是设计系统的所有者），
    /// 前端把当前配色报上来，这里把手势转交给窗口——同样是后置绑定。
    /// </summary>
    private Action<ThemePalette>? _applyTheme;

    public void BindTheme(Action<ThemePalette> applyTheme) => _applyTheme = applyTheme;

    public void ApplyTheme(ThemePalette palette) => _applyTheme?.Invoke(palette);

    public void Bind(
        Window window,
        Func<string, Task<string?>> pickDirectory,
        Func<string, Task> eval,
        Func<string, Task> push,
        Func<string, string?> resolveDroppedPath)
    {
        Window = window;
        _pickDirectory = pickDirectory;
        _eval = eval;
        _push = push;
        _resolveDroppedPath = resolveDroppedPath;
    }

    /// <summary>让用户指一个目录。窗口没绑定时返回 null（调用方按「用户取消」处理）。</summary>
    public Task<string?> PickDirectoryAsync(string title) =>
        _pickDirectory?.Invoke(title) ?? Task.FromResult<string?>(null);

    /// <summary>在渲染进程里执行一段脚本。桥接层的所有回包都走这里。</summary>
    public Task EvalAsync(string script) =>
        _eval?.Invoke(script) ?? throw new InvalidOperationException("窗口尚未绑定，无法执行脚本");

    /// <summary>宿主主动推送（命令执行的流式输出）。</summary>
    public Task PushAsync(string payloadJson) =>
        _push?.Invoke(payloadJson) ?? Task.CompletedTask;

    /// <summary>把拖入文件的「文件名」换回真实路径；拿不到返回 null，调用方降级。</summary>
    public string? ResolveDroppedPath(string name) => _resolveDroppedPath?.Invoke(name);
}
