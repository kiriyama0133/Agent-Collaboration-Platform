using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Kiriyama.AgentDesktop.Shell;

namespace Kiriyama.AgentDesktop.Style;

/// <summary>
/// 顶栏。窗口里唯一的宿主 UI：产品图标、标题、三键。
///
/// 「拖」和「三键」之所以能放在这里，是因为它与 WebView 是**上下排列而不是重叠**——
/// 原生 WebView 是独立的原生子窗口，永远盖在 Avalonia 的绘制层上面，
/// 任何叠在它之上的透明热区都收不到指针。这是这个平台给不了 Electron 那种
/// 「把标题栏画在网页里」的根本原因。
/// </summary>
public partial class TitleBar : UserControl
{
    private Window? _window;

    public TitleBar()
    {
        InitializeComponent();

        Apply(ThemePalette.Fallback);
    }

    /// <summary>窗口出现之后才能接线：拖拽 API 和 WindowHost 都要求窗口实例存在。</summary>
    public void Attach(Window window, WindowHost host)
    {
        _window = window;

        MinimizeButton.Click += (_, _) => host.Minimize();
        MaximizeButton.Click += (_, _) => host.ToggleMaximize();
        CloseButton.Click += (_, _) => host.Close();

        // 空白处按下即拖动；双击最大化。按钮会自己把 PointerPressed 标成 handled，
        // 所以点按钮不会把窗口拖走，这里不用再判来源。
        PointerPressed += OnBarPressed;
        DoubleTapped += (_, _) => host.ToggleMaximize();

        host.MaximizedChanged += (_, maximized) => SetMaximized(maximized);
        SetMaximized(host.IsMaximized);
    }

    /// <summary>
    /// 套用前端报上来的主题。顶栏的颜色、悬停底色、图标前景全部跟着走，
    /// 所以 WebView 里切主题时窗口 chrome 不会留在旧配色上。
    /// </summary>
    public void Apply(ThemePalette palette)
    {
        Bar.Background = palette.CardBrush;
        Bar.BorderBrush = palette.OutlineBrush;

        AppTitle.Foreground = palette.TitleBrush;

        // 产品图标是位图，不参与调色；深色主题下压一点亮度，避免白底图标在深色顶栏上发灰
        ProductIcon.Opacity = palette.Dark ? 0.92 : 1.0;
        MinimizeIcon.Foreground = palette.IconBrush;
        MaximizeIcon.Foreground = palette.IconBrush;
        CloseIcon.Foreground = palette.IconBrush;

        // HostStyles.axaml 里的按钮悬停色走 DynamicResource，从这里取值
        Resources["ChromeHoverBrush"] = palette.HoverBrush;
        Resources["ChromeCloseBrush"] = ThemePalette.DangerBrush;

        // 原生控件（ToolTip、滚动条、对话框）也要跟着换，否则深色界面上
        // 弹出一个浅色提示框。这是 Application 级属性，不是控件的。
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = palette.Dark
                ? Avalonia.Styling.ThemeVariant.Dark
                : Avalonia.Styling.ThemeVariant.Light;
        }
    }

    public void SetTitle(string title) => AppTitle.Text = title;

    private void SetMaximized(bool maximized) =>
        MaximizeIcon.Kind = maximized
            ? Material.Icons.MaterialIconKind.WindowRestore
            : Material.Icons.MaterialIconKind.WindowMaximize;

    private void OnBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _window?.BeginMoveDrag(e);
    }
}
