using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 界面资源服务：把构建产物目录以 <c>http://127.0.0.1:&lt;port&gt;/</c> 的形式喂给 WebView。
///
/// 为什么不能直接 <c>file://</c>：宿主界面是 ES module + Module Federation，
/// WebKit 对 <c>file://</c> 下跨源模块导入一律按 CORS 拒绝（origin 是 "null"），
/// <c>remoteEntry.js</c> 根本取不到。所以必须有个 http origin，但它的职责只有一条：
/// 把磁盘上的文件原样吐出去。没有 HMR、没有按需编译、没有文件监听——那些都是 dev server 的事，
/// 而这里的输入永远是已经 build 完的 dist。
///
/// Overlay 路由保留着：<c>/remotes/&lt;appId&gt;/...</c> 优先在
/// <c>&lt;userData&gt;/apps/&lt;appId&gt;/&lt;version&gt;/</c> 里找，找不到再回落到内置产物。
/// 这样动态安装 / OTA 换版本后不需要重新打包，也不需要重启外壳。
/// </summary>
public sealed class StaticServer : IAsyncDisposable
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".map"] = "application/json; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".ico"] = "image/x-icon",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".ttf"] = "font/ttf",
        [".otf"] = "font/otf",
        [".wasm"] = "application/wasm",
        [".txt"] = "text/plain; charset=utf-8",
        [".md"] = "text/markdown; charset=utf-8",
    };

    private readonly HttpListener _listener;
    private readonly string _root;
    private readonly AppPaths _paths;
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;

    /// <summary>WebView 该导航到的基地址，形如 <c>http://127.0.0.1:41235</c>（不带尾斜杠）。</summary>
    public string Origin { get; }

    /// <summary>实际提供文件的目录，日志里用得上（排查「加载了旧产物」时第一眼看的就是它）。</summary>
    public string Root => _root;

    private StaticServer(HttpListener listener, string root, AppPaths paths, int port)
    {
        _listener = listener;
        _root = root;
        _paths = paths;
        Origin = $"http://127.0.0.1:{port}";
    }

    public static Task<StaticServer> StartAsync(AppPaths paths, string root) =>
        StartAsync(paths, root, GetFreePort());

    /// <param name="port">指定端口，0 表示让系统分配。测试里想要稳定地址时才用得上。</param>
    public static Task<StaticServer> StartAsync(AppPaths paths, string root, int port)
    {
        var full = Path.GetFullPath(root);

        if (!File.Exists(Path.Combine(full, "index.html")))
        {
            throw new DirectoryNotFoundException(
                $"界面资源目录里没有 index.html：{full}\n先跑 `pnpm build:desktop` 生成产物。");
        }

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        var server = new StaticServer(listener, full, paths, port);
        server._acceptLoop = Task.Run(server.AcceptLoopAsync);
        return Task.FromResult(server);
    }

    /// <summary>
    /// HttpListener 不接受 <c>:0</c>，所以先借 TcpListener 探一个空闲端口再让出。
    /// 探测与绑定之间理论上存在竞态，命中概率极低，且失败会直接抛出、不会静默。
    /// </summary>
    private static int GetFreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();

        try
        {
            return ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        finally
        {
            probe.Stop();
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;

            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (_cts.IsCancellationRequested)
            {
                return;
            }
            catch (HttpListenerException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            // 每个请求单独跑：模块图一次能并发几十条，串行处理会把首屏拖成秒级
            _ = Task.Run(() => ServeAsync(context));
        }
    }

    private async Task ServeAsync(HttpListenerContext context)
    {
        var response = context.Response;

        try
        {
            response.Headers["Access-Control-Allow-Origin"] = "*";

            if (string.Equals(context.Request.HttpMethod, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                response.Headers["Access-Control-Allow-Methods"] = "GET, HEAD, OPTIONS";
                response.Headers["Access-Control-Allow-Headers"] = "*";
                response.StatusCode = 204;
                return;
            }

            var pathname = context.Request.Url?.AbsolutePath ?? "/";
            var resolved = Resolve(pathname);

            if (resolved.File is null)
            {
                response.StatusCode = 404;
                var body = Encoding.UTF8.GetBytes($"Not found: {pathname}");
                response.ContentType = "text/plain; charset=utf-8";
                response.ContentLength64 = body.Length;
                await response.OutputStream.WriteAsync(body).ConfigureAwait(false);
                return;
            }

            var info = new FileInfo(resolved.File);
            response.ContentType = ContentTypes.TryGetValue(info.Extension, out var type)
                ? type
                : "application/octet-stream";
            response.ContentLength64 = info.Length;

            if (resolved.IsOverlay)
            {
                // 换版本后要立刻生效；内置产物走强缓存，文件名带 hash，不存在陈旧问题
                response.Headers["Cache-Control"] = "no-cache";
            }

            if (string.Equals(context.Request.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            await using var stream = File.OpenRead(resolved.File);
            await stream.CopyToAsync(response.OutputStream).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 客户端提前断开（WebView 取消导航）会抛到这里，不必惊动日志
            if (ex is IOException or HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            Console.WriteLine($"[static-error] {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch
            {
                // 连接已经被对端关掉
            }
        }
    }

    private readonly record struct Resolution(string? File, bool IsOverlay);

    private Resolution Resolve(string pathname)
    {
        var decoded = Uri.UnescapeDataString(pathname);
        if (decoded.Length == 0) decoded = "/";

        // 先挡掉穿越，再谈解析。静态服务只认根目录下的文件，任何 `..` 都没有合法用途。
        if (decoded.Contains("..", StringComparison.Ordinal)) return new Resolution(null, false);

        if (decoded.StartsWith("/remotes/", StringComparison.Ordinal))
        {
            var rest = decoded["/remotes/".Length..];
            var slash = rest.IndexOf('/');

            if (slash > 0)
            {
                var appId = rest[..slash];
                var subPath = rest[(slash + 1)..];
                var overlayRoot = ActiveVersionDir(appId);

                if (overlayRoot is not null)
                {
                    var candidate = CombineInside(overlayRoot, subPath);
                    if (candidate is not null && File.Exists(candidate))
                    {
                        return new Resolution(candidate, true);
                    }
                }
            }
        }

        var file = CombineInside(_root, decoded);
        if (file is not null && File.Exists(file)) return new Resolution(file, false);

        // 前端路由用的是 history 模式，深链接要回落到 index.html，
        // 否则 WebView 里一切刷新都会变成 404。
        if (Path.GetExtension(decoded).Length == 0)
        {
            var index = Path.Combine(_root, "index.html");
            if (File.Exists(index)) return new Resolution(index, false);
        }

        return new Resolution(null, false);
    }

    /// <summary>
    /// 某个微应用当前生效版本的目录。
    ///
    /// 现在只按「有 remoteEntry.js 的最高版本号目录」来选：版本清单（installed.json）
    /// 属于安装器那一层，宿主还没接。等安装器落地后这里换成读清单即可，接口形状不用动。
    /// </summary>
    private string? ActiveVersionDir(string appId)
    {
        if (appId.Length == 0 || appId.Contains('/') || appId.Contains('\\')) return null;

        var appRoot = Path.Combine(_paths.RemoteAppsRoot, appId);
        if (!Directory.Exists(appRoot)) return null;

        string? best = null;
        var bestVersion = (Version?)null;

        foreach (var candidate in Directory.EnumerateDirectories(appRoot))
        {
            if (!File.Exists(Path.Combine(candidate, "remoteEntry.js"))) continue;

            var name = Path.GetFileName(candidate);
            if (!Version.TryParse(name, out var version)) continue;

            if (bestVersion is null || version > bestVersion)
            {
                bestVersion = version;
                best = candidate;
            }
        }

        return best;
    }

    private static string? CombineInside(string root, string relative)
    {
        var target = Path.GetFullPath(Path.Combine(root, relative.TrimStart('/')));
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;

        return target.StartsWith(prefix, StringComparison.Ordinal) ? target : null;
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);

        try
        {
            _listener.Stop();
            _listener.Close();
        }
        catch
        {
            // 已经停了
        }

        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop.ConfigureAwait(false);
            }
            catch
            {
                // 取消导致的退出
            }
        }

        _cts.Dispose();
    }
}
