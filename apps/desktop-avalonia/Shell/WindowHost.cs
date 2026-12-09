using System;
using Avalonia.Controls;

namespace Kiriyama.AgentDesktop.Shell;

/// <summary>
/// 窗口行为的唯一入口。
///
/// 为什么要包一层而不是到处写 <c>window.WindowState = ...</c>：
/// 顶栏按钮、桥接层（前端调的 window.minimize）、快捷键，三处都要改同一个状态，
/// 而一旦涉及「谁负责通知 UI 刷新图标」，直接操作 Window 就会写成三份重复逻辑。
/// 这里把状态和它的变更事件收在一起，UI 只订阅，桥只调用。
/// </summary>
public sealed class WindowHost
{
    private Window? _window;

    public Window? Current => _window;

    public bool IsMaximized => _window?.WindowState == WindowState.Maximized;

    /// <summary>最大化状态变化。顶栏用它切换「最大化 / 还原」图标。</summary>
    public event EventHandler<bool>? MaximizedChanged;

    /// <summary>窗口在构造完成后才能挂进来——它在 <c>InitializeComponent</c> 之后才存在。</summary>
    public void Attach(Window window)
    {
        _window = window;
        window.PropertyChanged += (_, args) =>
        {
            if (args.Property == Window.WindowStateProperty)
            {
                MaximizedChanged?.Invoke(this, IsMaximized);
            }
        };
    }

    public void Minimize()
    {
        if (_window is not null) _window.WindowState = WindowState.Minimized;
    }

    public void ToggleMaximize()
    {
        if (_window is null) return;

        _window.WindowState = _window.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    public void Close() => _window?.Close();
}
