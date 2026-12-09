using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Install;
using Kiriyama.AgentDesktop.Permissions;
using Microsoft.Extensions.Logging;

namespace Kiriyama.AgentDesktop.Bridge.Handlers;

/// <summary>
/// 微应用的安装、启停、私有数据与外链。
///
/// 这里是最需要「先问权限再做事」的一段：安装本身不需要授权（用户主动拖进来的就是意图），
/// 但装上之后的每一个越界动作——读私有目录、弹文件选择框、打开浏览器——都要过
/// <see cref="PermissionService"/>，并且以该微应用 manifest 里**声明过**为前提。
/// </summary>
public sealed class RemoteAppBridgeHandler : IBridgeHandler
{
    private readonly RemoteAppInstaller _installer;
    private readonly AppPrivateStorage _storage;
    private readonly PackageDownloader _downloader;
    private readonly PermissionService _permissions;
    private readonly AppPaths _paths;
    private readonly WindowBridge _window;
    private readonly ILogger<RemoteAppBridgeHandler> _logger;

    public RemoteAppBridgeHandler(
        RemoteAppInstaller installer,
        AppPrivateStorage storage,
        PackageDownloader downloader,
        PermissionService permissions,
        AppPaths paths,
        WindowBridge window,
        ILogger<RemoteAppBridgeHandler> logger)
    {
        _installer = installer;
        _storage = storage;
        _downloader = downloader;
        _permissions = permissions;
        _paths = paths;
        _window = window;
        _logger = logger;
    }

    public bool CanHandle(string method) => method.StartsWith("remoteApps.", StringComparison.Ordinal);

    public async Task<BridgeOutcome> HandleAsync(string method, JsonNode? parameters)
    {
        switch (method)
        {
            case "remoteApps.list":
                return BridgeOutcome.Success(await _installer.ListAsync());

            case "remoteApps.installFromPath":
            {
                var sourcePath = BridgeJson.Text(parameters, "sourcePath") ?? "";
                return BridgeOutcome.Success(await _installer.InstallAsync(sourcePath));
            }

            /// 内容上传：与 <see cref="PluginBridgeHandler"/> 同一个道理——WebView 里的
            /// <c>File</c> 没有路径，只能把字节端上来，宿主落成暂存目录再安装。
            case "remoteApps.installFromUpload":
            {
                var request = BridgeJson.Read<PackageUploadRequest>(parameters);
                var staged = await PackageUpload.StageAsync(_paths.StagingRoot, request);

                try
                {
                    var result = await _installer.InstallAsync(staged.Root);
                    _logger.LogInformation(
                        "从上传内容安装微应用：entries={Count} ok={Ok}",
                        request.Entries?.Count ?? 0,
                        result.Ok);

                    if (!result.Ok)
                    {
                        _logger.LogWarning("从上传内容安装微应用失败：{Error}", result.Error);
                    }

                    return BridgeOutcome.Success(result);
                }
                finally
                {
                    await staged.DisposeAsync();
                }
            }

            case "remoteApps.installFromUrl":
            {
                var url = BridgeJson.Text(parameters, "downloadUrl") ?? "";
                var sha = BridgeJson.Text(parameters, "expectedSha256");

                try
                {
                    var zip = await _downloader.DownloadAsync(url, sha);
                    try
                    {
                        return BridgeOutcome.Success(await _installer.InstallAsync(zip));
                    }
                    finally
                    {
                        TryDeleteFile(zip);
                    }
                }
                catch (InstallException ex)
                {
                    return BridgeOutcome.Success(RemoteAppInstallResult.Failure(ex.Message));
                }
            }

            case "remoteApps.rollback":
                return BridgeOutcome.Success(
                    await _installer.RollbackAsync(BridgeJson.Text(parameters, "appId") ?? ""));

            case "remoteApps.setEnabled":
            {
                var appId = BridgeJson.Text(parameters, "appId") ?? "";
                var enabled = BridgeJson.Flag(parameters, "enabled");

                return BridgeOutcome.Success(await _installer.SetEnabledAsync(appId, enabled));
            }

            case "remoteApps.uninstall":
            {
                var appId = BridgeJson.Text(parameters, "appId") ?? "";
                var removed = await _installer.UninstallAsync(appId);

                // 账本清空的同时把授权一起忘掉：否则重装一个同名应用会直接继承上一份信任
                if (removed) await _permissions.ForgetAsync(appId);

                return BridgeOutcome.Success(removed);
            }

            case "remoteApps.readReadme":
                return BridgeOutcome.Success(
                    await _installer.ReadReadmeAsync(BridgeJson.Text(parameters, "appId") ?? ""));

            case "remoteApps.readPrivateFile":
                return await WithPermissionAsync(
                    parameters,
                    PermissionKind.StoragePrivate,
                    "读取该应用自己的私有数据",
                    async (appId, _) =>
                        await _storage.ReadAsync(appId, BridgeJson.Text(parameters, "relativePath")));

            case "remoteApps.writePrivateFile":
                return await WithPermissionAsync(
                    parameters,
                    PermissionKind.StoragePrivate,
                    "写入该应用自己的私有数据",
                    async (appId, _) =>
                    {
                        await _storage.WriteAsync(
                            appId,
                            BridgeJson.Text(parameters, "relativePath"),
                            BridgeJson.Text(parameters, "content") ?? "");

                        return null;
                    });

            case "remoteApps.pickPath":
                return await WithPermissionAsync(
                    parameters,
                    PermissionKind.DialogOpen,
                    "打开系统的文件选择框",
                    async (_, _) => await PickAsync(parameters));

            case "remoteApps.openExternal":
                return await WithPermissionAsync(
                    parameters,
                    PermissionKind.ShellOpenExternal,
                    "用系统浏览器打开外部链接",
                    (_, _) => Task.FromResult<object?>(OpenExternal(BridgeJson.Text(parameters, "url"))));

            case "remoteApps.checkUpdates":
                // OTA 注册表协议还没定；返回空清单让界面显示「已是最新」而不是报错。
                // 真正的检查留给安装源那套（见 docs 里的 OTA 设计）。
                return BridgeOutcome.Success(Array.Empty<object>());

            default:
                return BridgeOutcome.Failure("invalid_request", $"未知的微应用方法：{method}");
        }
    }

    /// <summary>
    /// 统一权限闸门。
    ///
    /// 顺序是固定的：先取安装记录 → 再确认 manifest 声明 → 再问用户。
    /// 任何一步失败都返回 <c>permission_denied</c>，前端据此提示「该应用没有这项权限」，
    /// 而不是弹出一个语焉不详的「未知错误」。
    /// </summary>
    private async Task<BridgeOutcome> WithPermissionAsync(
        JsonNode? parameters,
        PermissionKind kind,
        string reason,
        Func<string, string, Task<object?>> action)
    {
        var appId = BridgeJson.Text(parameters, "appId") ?? "";
        if (string.IsNullOrEmpty(appId))
        {
            return BridgeOutcome.Failure("invalid_request", "缺少 appId");
        }

        var record = await _installer.FindAsync(appId);
        if (record is null)
        {
            return BridgeOutcome.Failure("not_installed", $"微应用 \"{appId}\" 未安装，无法调用宿主能力。");
        }

        var declared = DeclaredPermissions(record.Manifest);
        var allowed = await _permissions.EnsureDeclaredAsync(
            record.Id,
            record.Name,
            declared,
            kind,
            reason);

        if (!allowed)
        {
            _logger.LogInformation(
                "拒绝 {AppId} 的权限请求 {Permission}（声明：{Declared}）",
                appId,
                kind.ToTag(),
                declared.Count == 0 ? "无" : string.Join(",", declared));

            return BridgeOutcome.Failure(
                "permission_denied",
                $"微应用 \"{record.Name}\" 未被允许「{kind.ToDisplayName()}」。");
        }

        return BridgeOutcome.Success(await action(record.Id, record.Name));
    }

    private static List<string> DeclaredPermissions(JsonNode? manifest)
    {
        var result = new List<string>();
        if (manifest?["permissions"] is not JsonArray array) return result;

        foreach (var item in array)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var tag)) result.Add(tag);
        }

        return result;
    }

    /// <summary>
    /// 文件/目录选择。
    ///
    /// 必须回到 UI 线程：StorageProvider 会打开原生对话框，从后台线程调用在
    /// WebKitGTK 上会直接抛「not on UI thread」，而调用方是桥接层的异步任务。
    /// </summary>
    private Task<string?> PickAsync(JsonNode? parameters)
    {
        var options = BridgeJson.Object(parameters, "options");
        var kind = options?["kind"]?.GetValue<string>() ?? "file";
        var title = options?["title"]?.GetValue<string>() ?? (kind == "directory" ? "选择文件夹" : "选择文件");

        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var provider = _window.Window?.StorageProvider;
            if (provider is null) return null;

            if (string.Equals(kind, "directory", StringComparison.Ordinal))
            {
                var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = title,
                    AllowMultiple = false,
                });

                return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
            }

            var filters = new List<FilePickerFileType>();
            if (options?["filters"] is JsonArray declared)
            {
                foreach (var filter in declared)
                {
                    var name = filter?["name"]?.GetValue<string>();
                    if (filter?["extensions"] is not JsonArray extensions) continue;

                    var patterns = extensions
                        .Select(extension => extension?.GetValue<string>())
                        .Where(extension => !string.IsNullOrWhiteSpace(extension))
                        .Select(extension => extension!.StartsWith('.') ? $"*{extension}" : $"*.{extension}")
                        .ToArray();

                    if (patterns.Length > 0)
                    {
                        filters.Add(new FilePickerFileType(name ?? "文件") { Patterns = patterns });
                    }
                }
            }

            var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = filters.Count > 0 ? filters : null,
            });

            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        });
    }

    /// <summary>
    /// 打开外链。
    ///
    /// 只放行 http/https：<c>file://</c> 等于给微应用一个「读任意本地文件」的后门，
    /// 而自定义 scheme 可能触发系统里某个协议处理器的副作用。
    /// </summary>
    private static object? OpenExternal(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InstallException("只允许打开 http/https 链接。");
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return null;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // 暂存区会在下次安装时被覆盖
        }
    }
}
