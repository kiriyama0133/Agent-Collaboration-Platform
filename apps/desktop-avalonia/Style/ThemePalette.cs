using System;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Kiriyama.AgentDesktop.Style;

/// <summary>
/// WebView 里那套 MD3 主题在原生侧的最小镜像。
///
/// 顶栏是原生控件，但配色必须和 WebView 里的界面是同一套——否则一深一浅，
/// 窗口看起来像两个程序拼起来的。颜色不在 C# 里写死：前端把当前的
/// <c>--md-sys-color-*</c> 计算值报上来（见 <c>host-bridge.js</c> 的 readTheme），
/// 这里只负责把它变成画刷。
///
/// 只取五个色：表面、其上文字、卡片、其上文字、描边。再多就是重新实现一遍
/// 设计系统了，而顶栏只有这几个角色的需求。
/// </summary>
public sealed record ThemePalette(
    bool Dark,
    Color Surface,
    Color OnSurface,
    Color Card,
    Color Outline)
{
    /// <summary>前端还没上报时的兜底：与 globals.css 里的 .dark 默认值一致。</summary>
    public static readonly ThemePalette Fallback = new(
        Dark: true,
        Surface: Color.Parse("#141218"),
        OnSurface: Color.Parse("#e6e0e9"),
        Card: Color.Parse("#1d1b20"),
        Outline: Color.Parse("#49454f"));

    public IBrush SurfaceBrush => new ImmutableSolidColorBrush(Surface);

    public IBrush CardBrush => new ImmutableSolidColorBrush(Card);

    /// <summary>标题文字用次要前景色：顶栏是 chrome，不该和正文抢注意力。</summary>
    public IBrush TitleBrush => new ImmutableSolidColorBrush(Dimmer(OnSurface, 0.62));

    public IBrush IconBrush => new ImmutableSolidColorBrush(Dimmer(OnSurface, 0.78));

    public IBrush OutlineBrush => new ImmutableSolidColorBrush(Outline);

    /// <summary>按钮悬停：前景色压到 10% 透明度，深浅两套主题都成立。</summary>
    public IBrush HoverBrush => new ImmutableSolidColorBrush(Dimmer(OnSurface, 0.10));

    /// <summary>关闭键悬停的红，两套主题共用（这是窗口控件的惯例语义）。</summary>
    public static readonly IBrush DangerBrush = new ImmutableSolidColorBrush(Color.Parse("#c42b1c"));

    /// <summary>
    /// 从桥上报的字符串构造。任何一个色解析失败就整份回退——
    /// 半份主题比没有主题更难看（比如顶栏深、文字黑）。
    /// </summary>
    public static ThemePalette? TryCreate(
        bool dark,
        string? surface,
        string? onSurface,
        string? card,
        string? outline)
    {
        if (!TryParse(surface, out var s) ||
            !TryParse(onSurface, out var on) ||
            !TryParse(card, out var c) ||
            !TryParse(outline, out var o))
        {
            return null;
        }

        return new ThemePalette(dark, s, on, c, o);
    }

    /// <summary>
    /// 压透明度。Avalonia 12 的 <c>Color</c> 没有 WithAlpha，只能自己拼 ARGB——
    /// 颜色不变，只把 alpha 换掉。
    /// </summary>
    private static Color Dimmer(Color color, double factor)
    {
        var alpha = (byte)Math.Clamp(Math.Round(255 * factor), 0, 255);
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    private static bool TryParse(string? value, out Color color)
    {
        color = default;

        // 前端给的是 getComputedStyle 读到的 CSS 变量，正常是 #rrggbb；
        // 但颜色可能写成 rgb()/oklch()（Tailwind v4 会），那种这里解析不了，
        // 就当失败处理，由调用方回退到 Fallback。
        return !string.IsNullOrWhiteSpace(value) && Color.TryParse(value, out color);
    }
}
