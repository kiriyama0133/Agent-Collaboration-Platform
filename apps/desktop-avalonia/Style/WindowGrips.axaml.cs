using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;

namespace Kiriyama.AgentDesktop.Style;

/// <summary>
/// 无边框窗口的边缘缩放。
///
/// <c>WindowDecorations="None"</c> 去掉的不只是标题栏，还有系统给的缩放热区——
/// 窗口从此四面都拖不动，只能靠这个控件补回来。每块热区按下时把边交给
/// <see cref="Window.BeginResizeDrag"/>，由平台去驱动真正的缩放（X11 走
/// <c>_NET_WM_MOVERESIZE</c>，Wayland 走 <c>xdg_toplevel.resize</c>），
/// 应用侧不需要自己算尺寸。
///
/// 光标按边设置：用户把鼠标挪到窗口边缘时，看到的必须是「可以拖」的暗示，
/// 否则这 5px 跟普通空白没有区别。
/// </summary>
public partial class WindowGrips : UserControl
{
    /// <summary>热区厚度。与 MainWindow 里内容区的 Margin 是同一个数字。</summary>
    public const double Thickness = 5;

    private readonly Dictionary<Border, (WindowEdge Edge, StandardCursorType Cursor)> _regions;

    private Window? _window;

    public WindowGrips()
    {
        InitializeComponent();

        _regions = new Dictionary<Border, (WindowEdge, StandardCursorType)>
        {
            [North] = (WindowEdge.North, StandardCursorType.SizeNorthSouth),
            [South] = (WindowEdge.South, StandardCursorType.SizeNorthSouth),
            [West] = (WindowEdge.West, StandardCursorType.SizeWestEast),
            [East] = (WindowEdge.East, StandardCursorType.SizeWestEast),
            [NorthWest] = (WindowEdge.NorthWest, StandardCursorType.TopLeftCorner),
            [NorthEast] = (WindowEdge.NorthEast, StandardCursorType.TopRightCorner),
            [SouthWest] = (WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner),
            [SouthEast] = (WindowEdge.SouthEast, StandardCursorType.BottomRightCorner),
        };

        foreach (var (border, region) in _regions)
        {
            border.Cursor = new Cursor(region.Cursor);
            border.PointerPressed += (_, e) => OnRegionPressed(region.Edge, e);
        }
    }

    public void Attach(Window window) => _window = window;

    private void OnRegionPressed(WindowEdge edge, PointerPressedEventArgs e)
    {
        if (_window is null) return;
        if (!e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) return;

        // 标记已处理：缩放不只改尺寸，还会吃掉后手的拖拽语义，
        // 不拦下来会让同一次按下同时触发「移动窗口」。
        e.Handled = true;
        _window.BeginResizeDrag(edge, e);
    }
}
