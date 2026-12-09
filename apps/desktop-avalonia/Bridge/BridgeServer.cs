using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Kiriyama.AgentDesktop.Bridge.Handlers;
using Kiriyama.AgentDesktop.Host;

namespace Kiriyama.AgentDesktop.Bridge;

/// <summary>
/// 宿主侧唯一的桥入口。
///
/// 渲染进程只认识一个函数 `window.invokeCSharpAction(json)`，所有能力（文件系统、项目、
/// 设置、命令执行、窗口控制、安装器）都从这一个口进来，按 <c>method</c> 分派。
///
/// 分派本身分两层：领域 handler 认领自己的前缀（<c>plugins.*</c>、<c>remoteApps.*</c>…），
/// 剩下的老能力留在这里的 switch 里。之所以不全搬走，是因为 fs/projects/settings/shell
/// 只是「一个方法名 + 一个请求对象」的薄封装，单独开四个类除了增加跳转次数没有别的好处。
/// </summary>
public sealed class BridgeServer
{
    private static readonly JsonSerializerOptions JsonOptions = BridgeJson.Options;

    private readonly FileSystemHost _fs;
    private readonly ProjectStore _projects;
    private readonly SettingsStore _settings;
    private readonly ShellHost _shell;
    private readonly IReadOnlyList<IBridgeHandler> _handlers;
    private readonly WindowBridge _window;

    public BridgeServer(
        FileSystemHost fs,
        ProjectStore projects,
        SettingsStore settings,
        ShellHost shell,
        IEnumerable<IBridgeHandler> handlers,
        WindowBridge window)
    {
        _fs = fs;
        _projects = projects;
        _settings = settings;
        _shell = shell;
        _window = window;

        // 顺序即优先级：先注册的先生效。当前各 handler 的前缀互不重叠，
        // 但这个约定要写下来——将来出现「remoteApps.x 与 plugins.x 都想认领」时，
        // 结果由注册顺序决定，而不是随 DI 容器内部实现变化
        _handlers = handlers.ToArray();
    }

    /// <summary>处理一条请求。任何异常都要翻成桥能理解的结果，绝不能让异常逃回 WebView 事件循环。</summary>
    public async Task HandleAsync(string body)
    {
        long id = 0;

        try
        {
            var node = JsonNode.Parse(body) as JsonObject;
            if (node is null) return;

            id = ReadId(node);
            var method = node["method"]?.GetValue<string>() ?? "";
            var parameters = node["params"];

            var outcome = await DispatchAsync(method, parameters);
            await ReplyAsync(id, outcome);
        }
        catch (Exception ex)
        {
            await ReplyAsync(id, BridgeOutcome.Failure("unknown", ex.Message));
        }
    }

    private async Task<BridgeOutcome> DispatchAsync(string method, JsonNode? parameters)
    {
        foreach (var handler in _handlers)
        {
            if (handler.CanHandle(method))
            {
                return await handler.HandleAsync(method, parameters);
            }
        }

        switch (method)
        {
            case "fs":
                return await _fs.HandleAsync(Deserialize<FsRequestDto>(parameters));

            case "projects":
                return await HandleProjectsAsync(Deserialize<ProjectRequestDto>(parameters));

            case "shell":
                return await _shell.HandleAsync(Deserialize<ShellRequestDto>(parameters));

            case "settings.get":
                return BridgeOutcome.Success(await _settings.GetAsync());

            case "settings.update":
                return await HandleSettingsUpdateAsync(parameters);

            case "host.log":
                return HandleHostLog(parameters);

            case "host.push":
                // 流式事件由宿主主动推，渲染侧不需要发；保留这个 case 只为让错误信息明确
                return BridgeOutcome.Failure("invalid_request", "host.push 是宿主单向通道，不可调用");

            default:
                return BridgeOutcome.Failure("unknown", $"未知的桥方法：{method}");
        }
    }

    private async Task<BridgeOutcome> HandleProjectsAsync(ProjectRequestDto request)
    {
        switch (request.Method)
        {
            case "list":
            {
                var all = await _projects.LoadAsync();
                // 真实路径不出宿主：渲染进程只该看到 id / name / createdAt
                return BridgeOutcome.Success(all
                    .OrderByDescending(p => p.CreatedAt, StringComparer.Ordinal)
                    .Select(p => new { id = p.Id, name = p.Name, createdAt = p.CreatedAt })
                    .ToArray());
            }

            case "create":
            {
                var created = await _projects.CreateAsync(request.Name ?? "");
                return BridgeOutcome.Success(created is null
                    ? null
                    : new { id = created.Id, name = created.Name, createdAt = created.CreatedAt });
            }

            case "rename":
            {
                if (string.IsNullOrEmpty(request.Id) || string.IsNullOrEmpty(request.Name))
                {
                    return BridgeOutcome.Failure("invalid_request", "rename 需要 id 与 name");
                }

                await _projects.RenameAsync(request.Id, request.Name);
                return BridgeOutcome.Success(null);
            }

            case "remove":
            {
                if (string.IsNullOrEmpty(request.Id))
                {
                    return BridgeOutcome.Failure("invalid_request", "remove 需要 id");
                }

                await _projects.RemoveAsync(request.Id);
                return BridgeOutcome.Success(null);
            }

            default:
                return BridgeOutcome.Failure("invalid_request", $"未知的项目方法：{request.Method}");
        }
    }

    private async Task<BridgeOutcome> HandleSettingsUpdateAsync(JsonNode? parameters)
    {
        if (parameters is not JsonObject patch)
        {
            return BridgeOutcome.Failure("invalid_request", "settings.update 需要对象参数");
        }

        return BridgeOutcome.Success(await _settings.UpdateAsync(patch));
    }

    /// <summary>
    /// 页面侧未捕获错误。WebView 没有可打开的控制台，模块加载失败又不会显示在任何地方，
    /// 这条通道是排查「窗口空白且宿主日志干净」的唯一线索，所以只落到 stderr，不存盘。
    /// </summary>
    private static BridgeOutcome HandleHostLog(JsonNode? parameters)
    {
        var level = parameters?["level"]?.GetValue<string>() ?? "info";
        var message = parameters?["message"]?.GetValue<string>() ?? "";
        var detail = parameters?["detail"]?.GetValue<string>() ?? "";

        Console.Error.WriteLine(string.IsNullOrEmpty(detail)
            ? $"[page:{level}] {message}"
            : $"[page:{level}] {message} | {detail}");

        return BridgeOutcome.Success(null);
    }

    /// <summary>
    /// 把拖入的 File 解析成真实路径。
    ///
    /// 已迁到 <see cref="Handlers.WindowBridgeHandler"/>：它和窗口状态同属「窗口这一层」，
    /// 放在这里会让桥入口重新变成一个大 switch。
    /// </summary>
    private async Task ReplyAsync(long id, BridgeOutcome outcome)
    {
        var payload = new JsonObject { ["id"] = id };

        if (outcome.Ok)
        {
            payload["ok"] = true;
            payload["value"] = outcome.Value is null ? null : JsonSerializer.SerializeToNode(outcome.Value, JsonOptions);
        }
        else
        {
            payload["ok"] = false;
            payload["error"] = new JsonObject
            {
                ["code"] = outcome.Code ?? "unknown",
                ["message"] = outcome.Message ?? "未知错误",
            };
        }

        var json = payload.ToJsonString();
        var literal = JsonSerializer.Serialize(json);
        await _window.EvalAsync($"window.__hostBridgeResolve({literal})");
    }

    /// <summary>宿主主动推送（目前只有命令执行的流式输出用它）。</summary>
    public Task PushAsync(string payloadJson)
    {
        var literal = JsonSerializer.Serialize(payloadJson);
        return _window.EvalAsync($"window.__hostBridgeEmit({literal})");
    }

    private static long ReadId(JsonObject node)
    {
        var raw = node["id"];
        if (raw is null) return 0;

        try
        {
            return raw.GetValue<long>();
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static T Deserialize<T>(JsonNode? parameters) where T : new() => BridgeJson.Read<T>(parameters);
}
