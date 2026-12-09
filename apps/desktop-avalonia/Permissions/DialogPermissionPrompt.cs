using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Kiriyama.AgentDesktop.Permissions;

/// <summary>
/// 原生权限确认框。
///
/// 用代码搭而不是 XAML：这个框只有一次会出现在应用生命周期里（用户点「允许」之后
/// 账本就记住了），给它单独一个 .axaml 会让「窗口无样式」这件事散落在两个文件里。
///
/// 刻意做成无边框卡片：它和主窗口同属一个视觉体系，且不跟随系统装饰——
/// 在 Linux 上系统标题栏的样式完全不可控，一出现就把整个应用的质感打破。
/// </summary>
public sealed class DialogPermissionPrompt : IPermissionPrompt
{
    private readonly Func<Window?> _ownerProvider;

    public DialogPermissionPrompt(Func<Window?> ownerProvider) => _ownerProvider = ownerProvider;

    public async Task<bool> AskAsync(PermissionPromptRequest request, CancellationToken ct = default)
    {
        var owner = _ownerProvider();
        if (owner is null) return false;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // 调用方可能来自桥接层的后台线程，窗口操作必须回到 UI 线程
        await Dispatcher.UIThread.InvokeAsync(() => _ = ShowAsync(owner, request, completion));

        try
        {
            return await completion.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task ShowAsync(
        Window owner,
        PermissionPromptRequest request,
        TaskCompletionSource<bool> completion)
    {
        try
        {
            var dialog = Build(request);
            completion.TrySetResult(await dialog.ShowDialog<bool>(owner).ConfigureAwait(true));
        }
        catch (Exception)
        {
            // 弹不出来就等于拒绝。静默返回 false 比把异常抛回桥接层好——
            // 后者会让前端看到一条「未知错误」，掩盖了真正的原因
            completion.TrySetResult(false);
        }
    }

    private static Window Build(PermissionPromptRequest request)
    {
        var title = new TextBlock
        {
            Text = $"{request.SubjectName} 请求权限",
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush("#E6EDF3"),
        };

        var permission = new TextBlock
        {
            Text = request.Kind.ToDisplayName(),
            FontSize = 13,
            Foreground = Brush("#9FE1CB"),
            Margin = new Thickness(0, 10, 0, 0),
        };

        var reason = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(request.Reason) ? "该操作需要你的确认。" : request.Reason,
            FontSize = 13,
            LineHeight = 20,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#9AA0A6"),
            Margin = new Thickness(0, 6, 0, 0),
        };

        var hint = new TextBlock
        {
            Text = "你的选择会被记住，之后可以在设置里修改。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#6E7681"),
            Margin = new Thickness(0, 14, 0, 0),
        };

        var deny = new Button
        {
            Content = "拒绝",
            MinWidth = 88,
            Background = Brush("#1C2027"),
            Foreground = Brush("#C9D1D9"),
            BorderBrush = Brush("#30363D"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 8),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };

        var allow = new Button
        {
            Content = "允许",
            MinWidth = 88,
            Background = Brush("#2F81F7"),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 8),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Margin = new Thickness(0, 22, 0, 0),
            Children = { deny, allow },
        };

        var body = new StackPanel
        {
            Margin = new Thickness(24, 22, 24, 22),
            Children = { title, permission, reason, hint, buttons },
        };

        var card = new Border
        {
            Background = Brush("#16181D"),
            BorderBrush = Brush("#2A2F37"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = body,
        };

        var window = new Window
        {
            WindowDecorations = WindowDecorations.None,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Background = Brush("#0F0F12"),
            Content = new Border { Padding = new Thickness(1), Child = card },
            Width = 420,
        };

        deny.Click += (_, _) => window.Close(false);
        allow.Click += (_, _) => window.Close(true);

        // 无边框窗口没有系统拖动区，自己补上：「抓住卡片空白处能移动」是人对对话框的默认期待
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(window).Properties.IsLeftButtonPressed)
            {
                window.BeginMoveDrag(e);
            }
        };

        // Esc 等价于拒绝
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) window.Close(false);
        };

        return window;
    }

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
