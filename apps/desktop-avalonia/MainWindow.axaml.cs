using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Kiriyama.AgentDesktop.Composition;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Shell;

namespace Kiriyama.AgentDesktop;

/// <summary>
/// 桌面外壳。窗口本身只做三件事：承载 WebView、把宿主服务接进窗口、把原生事件转成桥调用。
/// 界面全部在 WebView 里——这个壳刻意不含任何业务 UI。
///
/// 依赖注入的分界线：业务服务（安装器、权限、文件系统、桥接分派）全部由容器构造，
/// 这里只做「接线」——把窗口实例、脚本求值、拖放缓存交给 <see cref="WindowBridge"/>。
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// 拖入文件的真实路径缓存，键是文件名。
    ///
    /// WebView 里的 <c>File</c> 对象不携带路径（WebKitGTK 没有 Electron <c>webUtils</c>
    /// 的等价扩展），所以只能在原生拖放事件里先记下来，等渲染侧来问。
    /// 这是「尽力而为」：WebView 若在内部吞掉了拖放事件，这里就是空的，
    /// 渲染侧会拿到 null 并降级为上传内容。
    /// </summary>
    private readonly Dictionary<string, string> _droppedPaths = new(StringComparer.Ordinal);

    private readonly HostServices _services;

    private StaticServer? _server;

    /// <summary>自检只跑一次：多次导航会让后一次覆盖前一次的结果。</summary>
    private bool _probeStarted;

    public MainWindow(HostServices services)
    {
        InitializeComponent();

        _services = services;

        services.WindowHost.Attach(this);

        // 顶栏是原生控件（不与 WebView 重叠），拖动与三键直接由它处理
        TopBar.Attach(this, services.WindowHost);
        TopBar.SetTitle("Agent Workspace");

        // 边缘缩放：只在「正常」状态存在。最大化之后窗口没有边，热区留着只会挡住
        // 顶栏贴边的交互，所以连内容区的 5px 边距一起收掉。
        Grips.Attach(this);
        services.WindowHost.MaximizedChanged += (_, maximized) => ApplyWindowedLayout(!maximized);
        ApplyWindowedLayout(!services.WindowHost.IsMaximized);

        // 主题由 WebView 里的前端决定：它把 MD3 颜色报上来，这里同时改窗口底色和顶栏
        services.WindowBridge.BindTheme(palette =>
        {
            Background = palette.SurfaceBrush;
            TopBar.Apply(palette);

            Console.WriteLine(
                $"[theme] {(palette.Dark ? "dark" : "light")} surface={palette.Surface} card={palette.Card}");
        });

        // 业务服务在容器里构造时窗口还不存在，这里把真实实现补上
        services.WindowBridge.Bind(this, PickDirectoryAsync, EvalAsync, PushEventAsync, ResolveDroppedPath);

        Web.NavigationCompleted += OnNavigationCompleted;
        Web.WebMessageReceived += OnWebMessageReceived;

        // 原生层先接一道拖放：能拿到路径就缓存，拿不到也不影响 WebView 自己的 HTML5 拖拽
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Closed += OnClosed;

        // 起服务要 IO，构造函数里不能 await；先让窗口出来，再导航
        _ = StartWebAsync();
    }

    /// <summary>
    /// 有边 vs 无边两种布局。
    ///
    /// 边距不是装饰，是缩放热区的立足之地：热区在 WebView 之外，必须让出那 5px。
    /// 最大化时窗口贴着屏幕边，既不需要也没法缩放，边距归零、热区隐藏，
    /// 内容才能铺满整个屏幕。
    /// </summary>
    private void ApplyWindowedLayout(bool windowed)
    {
        var inset = windowed ? Style.WindowGrips.Thickness : 0;

        ShellContent.Margin = new Thickness(inset);
        Grips.IsVisible = windowed;
    }

    /// <summary>
    /// 把构建产物以本地 http origin 提供给 WebView。
    ///
    /// 这里没有「等 dev server 起来」「挂不上就重载」那一套：输入是已经 build 完的
    /// dist，文件要么在要么不在，不存在「正在编译」的中间态。加载失败就是真失败，
    /// 直接换成错误页，而不是靠重试把问题盖过去。
    ///
    /// <c>AGENT_DESKTOP_URL</c> / <c>--url=</c> 仍然保留：调试时想指向别的实例
    /// （比如 vite preview）时有用，但不作为常规启动路径。
    /// </summary>
    private async Task StartWebAsync()
    {
        var overrideUrl = ResolveOverrideUrl();
        if (overrideUrl is not null)
        {
            Console.WriteLine($"[shell] 使用外部地址启动：{overrideUrl}");
            Web.Source = new Uri(overrideUrl);
            return;
        }

        try
        {
            var root = WebRoot.Resolve();
            _server = await StaticServer.StartAsync(_services.Paths, root);

            Console.WriteLine($"[shell] 界面资源服务：{_server.Origin} ← {_server.Root}");
            Web.Source = new Uri(_server.Origin + "/");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[shell-error] {ex.GetType().Name}: {ex.Message}");
            Web.NavigateToString(ErrorPage(ex.Message));
        }
    }

    private static string? ResolveOverrideUrl()
    {
        foreach (var arg in Environment.GetCommandLineArgs())
        {
            if (arg.StartsWith("--url=", StringComparison.Ordinal))
            {
                return arg["--url=".Length..];
            }
        }

        var configured = Environment.GetEnvironmentVariable("AGENT_DESKTOP_URL");
        return string.IsNullOrWhiteSpace(configured) ? null : configured;
    }

    private void OnNavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            Web.NavigateToString(ErrorPage($"导航失败：{Web.Source}"));
            return;
        }

        _ = InspectMountAsync();
    }

    /// <summary>
    /// 确认界面真的挂上了。
    ///
    /// 静态产物不存在「编译慢」的借口，所以这里只做观察，不做重载：没挂上就打一条
    /// 带诊断信息的日志（配合 <c>AGENT_DESKTOP_PROBE=1</c> 能拿到桥与磁盘的实测结果），
    /// 让问题暴露在第一次运行，而不是被一次幸运的重试掩盖。
    /// </summary>
    private async Task InspectMountAsync()
    {
        try
        {
            await Task.Delay(1200);

            var mounted = await Web.InvokeScript(
                "!!(document.getElementById('app') && document.getElementById('app').childElementCount > 0)");

            if (mounted is not null && mounted.Contains("true", StringComparison.Ordinal))
            {
                if (Environment.GetEnvironmentVariable("AGENT_DESKTOP_PROBE") == "1" && !_probeStarted)
                {
                    _probeStarted = true;
                    await RunProbeAsync();
                }

                return;
            }

            Console.WriteLine("[shell] 界面未挂载：检查 wwwroot 是否为最新产物，以及 host-bridge.js 是否已注入");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[shell-error] {ex.GetType().Name}: {ex.Message}");
        }
    }

    private async void OnClosed(object? sender, EventArgs e)
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
            _server = null;
        }
    }

    private void OnWebMessageReceived(object? sender, WebMessageReceivedEventArgs e)
    {
        // 不 await：一条消息处理期间不能堵住 WebView 的事件循环，否则并发请求会排队
        _ = _services.Bridge.HandleAsync(e.Body ?? "");
    }

    private async Task EvalAsync(string script)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            await Web.InvokeScript(script);
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() => Web.InvokeScript(script));
    }

    /// <summary>
    /// 启动自检：把「页面挂没挂上、桥在不在、桥能不能真的读到磁盘」一次问清。
    ///
    /// 用 <c>window.__hostProbe</c> 中转而不是让脚本 return：WebKit 的
    /// <c>evaluateJavaScript</c> 不解析 Promise，async IIFE 的返回值只能拿到 null。
    /// </summary>
    private async Task RunProbeAsync()
    {
        try
        {
            // AfterLoadAsync 已经确认过 #app 有内容，这里再给 MF 的懒加载留一点时间
            await Task.Delay(2500);

            await Web.InvokeScript(ProbeScript);


            for (var attempt = 0; attempt < 20; attempt += 1)
            {
                await Task.Delay(250);
                var result = await Web.InvokeScript("window.__hostProbe");

                if (!string.IsNullOrEmpty(result) && result != "null")
                {
                    Console.WriteLine($"[probe] {result}");
                    return;
                }
            }

            Console.WriteLine("[probe] 超时：页面在 5 秒内没有回报结果");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[probe-error] {ex.GetType().Name}: {ex.Message}");
        }
    }

    private const string ProbeScript = """
        (function () {
          window.__hostProbe = null;
          var out = {
            at: new Date().toISOString(),
            readyState: document.readyState,
            href: location.href,
            title: document.title,
            bodyLen: document.body ? document.body.innerHTML.length : -1,
            appChildren: document.getElementById('app') ? document.getElementById('app').childElementCount : -1,
            vueMounted: !!document.querySelector('[data-v-app]'),
            bridge: typeof window.agentBridge,
            hostKind: window.agentBridge && window.agentBridge.hostInfo ? window.agentBridge.hostInfo.kind : null,
            shell: !!(window.agentBridge && window.agentBridge.shell)
          };
          var b = window.agentBridge;
          var steps = [];
          if (b && b.fs) {
            steps.push(b.fs({ scope: { kind: 'app' }, method: 'readdirEntries', path: '/' })
              .then(function (r) { out.appRoot = r.ok ? ('ok:' + r.value.length) : ('err:' + r.error.code); })
              .catch(function (e) { out.appRoot = 'throw:' + e.message; }));
          }
          if (b && b.settings) {
            steps.push(b.settings.get()
              .then(function (s) { out.settingsGroups = Object.keys(s || {}).length; })
              .catch(function (e) { out.settingsGroups = 'throw:' + e.message; }));
          }
          if (b && b.projects) {
            steps.push(b.projects({ method: 'list' })
              .then(function (r) { out.projects = r.ok ? ('ok:' + r.value.length) : ('err:' + r.error.code); })
              .catch(function (e) { out.projects = 'throw:' + e.message; }));
          }
          Promise.all(steps).then(function () { window.__hostProbe = JSON.stringify(out); });

        })()
        """;

    private Task PushEventAsync(string payloadJson) => _services.Bridge.PushAsync(payloadJson);

    private string? ResolveDroppedPath(string name) =>
        _droppedPaths.TryGetValue(name, out var path) && File.Exists(path) ? path : null;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer?.TryGetFiles();
        e.DragEffects = files is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var items = e.DataTransfer?.TryGetFiles();
        if (items is null) return;

        foreach (var item in items)
        {
            var path = item.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) continue;

            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
            if (!string.IsNullOrEmpty(name)) _droppedPaths[name] = path;
        }
    }

    /// <summary>让用户指一个本地文件夹（插件安装包的目录选择入口）。</summary>
    private async Task<string?> PickDirectoryAsync(string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = string.IsNullOrWhiteSpace(title) ? "选择文件夹" : title,
            AllowMultiple = false,
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private static string ErrorPage(string detail) => $$"""
        <!doctype html>
        <html><head><meta charset="utf-8"><style>
        html,body{margin:0;height:100%;background:#0f1115;color:#e6edf3;
          font-family:system-ui,-apple-system,'Noto Sans CJK SC',sans-serif;
          display:flex;align-items:center;justify-content:center}
        .box{max-width:560px;padding:0 28px}
        h1{font-size:20px;font-weight:500;margin:0 0 14px;color:#f7c1c1}
        p{font-size:14px;line-height:1.7;color:#9aa0a6;margin:0 0 10px}
        code{background:#161b22;border:1px solid #30363d;border-radius:6px;
          padding:2px 6px;font-size:13px;color:#9fe1cb}
        pre{background:#161b22;border:1px solid #30363d;border-radius:10px;
          padding:14px;font-size:13px;color:#c9d1d9;margin:16px 0 0;white-space:pre-wrap}
        </style></head><body><div class="box">
        <h1>界面加载失败</h1>
        <p>外壳没有拿到可用的界面资源。它读的是程序目录下的 <code>wwwroot</code>，
          由前端构建产物同步而来。</p>
        <pre>{{detail}}</pre>
        <p style="margin-top:16px">重新生成并启动：</p>
        <pre>pnpm dev:desktop</pre>
        <p>只重建界面产物（不启动外壳）：<code>pnpm build:desktop</code></p>
        </div></body></html>
        """;
}
