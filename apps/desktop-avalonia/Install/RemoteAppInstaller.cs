using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Install.Validation;
using Microsoft.Extensions.Logging;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 微应用安装器：把「用户拖进来的 zip / 文件夹」变成一份可被静态服务提供的微应用。
///
/// 安装是一个**原子动作**：先在暂存区把包铺好，校验通过后才 <c>Directory.Move</c>
/// 到正式目录。任何一步失败，正式目录都没被碰过——不会出现「装了一半、
/// 侧栏里有个点进去白屏的入口」。
///
/// 版本目录是 <c>apps/&lt;id&gt;/&lt;version&gt;/</c>，回滚就是换 <c>activeVersion</c> 指向，
/// 所以旧版本不会被升级覆盖掉，回滚是瞬时的、不需要网络。
/// </summary>
public sealed class RemoteAppInstaller
{
    private const string ManifestFileName = "app.manifest.json";

    private readonly AppPaths _paths;
    private readonly InstallStateStore _state;
    private readonly IValidator<RemoteAppManifestView> _validator;
    private readonly ILogger<RemoteAppInstaller> _logger;

    public RemoteAppInstaller(
        AppPaths paths,
        InstallStateStore state,
        IValidator<RemoteAppManifestView> validator,
        ILogger<RemoteAppInstaller> logger)
    {
        _paths = paths;
        _state = state;
        _validator = validator;
        _logger = logger;
    }

    public async Task<IReadOnlyList<InstalledRemoteAppDto>> ListAsync(CancellationToken ct = default)
    {
        var document = await _state.ReadAsync<RemoteAppStateDocument>(_paths.RemoteAppsStateFile, ct)
            .ConfigureAwait(false);

        return document.Apps
            .OrderBy(app => app.InstalledAt)
            .Select(ToDto)
            .ToArray();
    }

    public async Task<RemoteAppRecord?> FindAsync(string appId, CancellationToken ct = default)
    {
        var document = await _state.ReadAsync<RemoteAppStateDocument>(_paths.RemoteAppsStateFile, ct)
            .ConfigureAwait(false);

        return document.Apps.FirstOrDefault(app => string.Equals(app.Id, appId, StringComparison.Ordinal));
    }

    public async Task<RemoteAppInstallResult> InstallAsync(string sourcePath, CancellationToken ct = default)
    {
        PackageLayout? package = null;
        string? staged = null;

        try
        {
            package = await PackageReader
                .OpenAsync(sourcePath, _paths.StagingRoot, "remote-app", ct)
                .ConfigureAwait(false);

            var manifestRoot = PackageReader.ResolveManifestRoot(package.Root, ManifestFileName)
                ?? throw new InstallException($"微应用包格式无效：未找到 {ManifestFileName}。");

            var manifestPath = Path.Combine(manifestRoot, ManifestFileName);
            var manifest = await ReadManifestAsync(manifestPath, ct).ConfigureAwait(false);

            var view = RemoteAppManifestView.From(manifest);
            var validation = await _validator.ValidateAsync(view, ct).ConfigureAwait(false);

            if (!validation.IsValid)
            {
                var details = string.Join("；", validation.Errors.Select(error => error.ErrorMessage));
                throw new InstallException($"{ManifestFileName} 契约校验失败：{details}");
            }

            var entry = view.Entry!;
            if (!File.Exists(Path.Combine(manifestRoot, entry)))
            {
                throw new InstallException($"微应用包缺少联邦入口文件：{entry}");
            }

            var appId = Segments.Sanitize(view.Id!, "id");
            var version = Segments.Sanitize(view.Version!, "version");

            var installRoot = Path.Combine(_paths.RemoteAppsRoot, appId);
            var versionDir = Path.Combine(installRoot, version);

            // 先在暂存区完整铺好：复制过程中的任何失败都不会污染正式目录
            staged = Path.Combine(_paths.StagingRoot, $"staged-{appId}-{version}-{Guid.NewGuid():N}");
            await CopyDirectoryAsync(manifestRoot, staged, ct).ConfigureAwait(false);

            Directory.CreateDirectory(installRoot);

            // 同版本重装：先删旧目录。这里不做「原地覆盖」，因为残留文件
            // （上一版有、这一版没有的 chunk）会让 MF 加载到不存在的入口
            if (Directory.Exists(versionDir))
            {
                Directory.Delete(versionDir, recursive: true);
            }

            Directory.Move(staged, versionDir);
            staged = null;

            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var record = await UpsertAsync(appId, version, installRoot, manifest, now, ct).ConfigureAwait(false);

            _logger.LogInformation("微应用已安装 {AppId}@{Version} → {Dir}", appId, version, versionDir);

            return RemoteAppInstallResult.Success(ToDto(record));
        }
        catch (InstallException ex)
        {
            _logger.LogWarning("微应用安装被拒绝：{Reason}", ex.Message);
            return RemoteAppInstallResult.Failure(ex.Message);
        }
        catch (JsonException ex)
        {
            return RemoteAppInstallResult.Failure($"{ManifestFileName} 不是合法的 JSON：{ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "微应用安装失败");
            return RemoteAppInstallResult.Failure($"安装失败：{ex.Message}");
        }
        finally
        {
            // 这两步顺序不能换：暂存目录要先删，包目录可能是它的兄弟目录
            if (staged is not null) TryDelete(staged);
            if (package is not null) await package.DisposeAsync().ConfigureAwait(false);
        }
    }

    public async Task<RemoteAppInstallResult> RollbackAsync(string appId, CancellationToken ct = default)
    {
        var record = await FindAsync(appId, ct).ConfigureAwait(false);
        if (record is null) return RemoteAppInstallResult.Failure($"微应用 \"{appId}\" 未安装。");
        if (string.IsNullOrEmpty(record.PreviousVersion))
        {
            return RemoteAppInstallResult.Failure($"微应用 \"{record.Name}\" 没有可回滚的历史版本。");
        }

        var previousDir = Path.Combine(record.InstallRoot, record.PreviousVersion);
        if (!Directory.Exists(previousDir))
        {
            return RemoteAppInstallResult.Failure(
                $"上一版本 {record.PreviousVersion} 的目录已不存在，无法回滚。请重新安装。");
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var updated = await UpdateRecordAsync(appId, target =>
        {
            (target.ActiveVersion, target.PreviousVersion) = (target.PreviousVersion!, target.ActiveVersion);
            target.UpdatedAt = now;
        }, ct).ConfigureAwait(false);

        _logger.LogInformation("微应用已回滚 {AppId} → {Version}", appId, updated!.ActiveVersion);

        return RemoteAppInstallResult.Success(ToDto(updated));
    }

    public async Task<InstalledRemoteAppDto?> SetEnabledAsync(string appId, bool enabled, CancellationToken ct = default)
    {
        var updated = await UpdateRecordAsync(appId, record =>
        {
            record.Enabled = enabled;
            record.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }, ct).ConfigureAwait(false);

        return updated is null ? null : ToDto(updated);
    }

    public async Task<bool> UninstallAsync(string appId, CancellationToken ct = default)
    {
        var record = await FindAsync(appId, ct).ConfigureAwait(false);
        if (record is null) return false;

        // 先改账本再删文件：反过来的话，删除失败会留下一个「指向空目录」的记录，
        // 前端会在侧栏渲染一个永远加载不出来的入口
        await _state.UpdateAsync<RemoteAppStateDocument>(_paths.RemoteAppsStateFile, document =>
        {
            document.Apps.RemoveAll(app => string.Equals(app.Id, appId, StringComparison.Ordinal));
            return document;
        }, ct).ConfigureAwait(false);

        if (Directory.Exists(record.InstallRoot))
        {
            try
            {
                Directory.Delete(record.InstallRoot, recursive: true);
            }
            catch (IOException ex)
            {
                // WebView 可能还持有该版本的文件句柄，文件删不掉不算失败：
                // 账本已经清了，下次安装会覆盖同名版本目录
                _logger.LogWarning(ex, "微应用 {AppId} 的目录未能删除，保留在 {Dir}", appId, record.InstallRoot);
            }
        }

        _logger.LogInformation("微应用已卸载 {AppId}", appId);
        return true;
    }

    public async Task<string?> ReadReadmeAsync(string appId, CancellationToken ct = default)
    {
        var record = await FindAsync(appId, ct).ConfigureAwait(false);
        if (record is null) return null;

        var declared = record.Manifest?["readme"]?.GetValue<string>();

        foreach (var candidate in new[] { declared, "README.md", "readme.md" })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;

            var path = Path.Combine(record.InstallRoot, record.ActiveVersion, candidate);
            if (File.Exists(path)) return await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        }

        return null;
    }

    private static async Task<JsonNode> ReadManifestAsync(string path, CancellationToken ct)
    {
        var text = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        return JsonNode.Parse(text) ?? throw new JsonException("清单内容为空");
    }

    private async Task<RemoteAppRecord> UpsertAsync(
        string appId,
        string version,
        string installRoot,
        JsonNode manifest,
        long now,
        CancellationToken ct)
    {
        RemoteAppRecord? stored = null;

        await _state.UpdateAsync<RemoteAppStateDocument>(_paths.RemoteAppsStateFile, document =>
        {
            var existing = document.Apps.FirstOrDefault(app =>
                string.Equals(app.Id, appId, StringComparison.Ordinal));

            if (existing is null)
            {
                existing = new RemoteAppRecord
                {
                    Id = appId,
                    InstalledAt = now,
                };

                document.Apps.Add(existing);
            }
            else if (!string.Equals(existing.ActiveVersion, version, StringComparison.Ordinal))
            {
                // 升级才记 previousVersion；同版本重装不该把「可回滚目标」冲掉
                existing.PreviousVersion = existing.ActiveVersion;
            }

            existing.FederationName = manifest["federationName"]?.GetValue<string>() ?? appId;
            existing.Guid = manifest["guid"]?.GetValue<string>() ?? "";
            existing.Name = manifest["name"]?.GetValue<string>() ?? appId;
            existing.ActiveVersion = version;
            existing.InstallRoot = installRoot;
            existing.Manifest = manifest.DeepClone();
            existing.Enabled = true;
            existing.UpdatedAt = now;

            stored = existing;
            return document;
        }, ct).ConfigureAwait(false);

        return stored ?? throw new InvalidOperationException("写入微应用账本失败");
    }

    private async Task<RemoteAppRecord?> UpdateRecordAsync(
        string appId,
        Action<RemoteAppRecord> mutate,
        CancellationToken ct)
    {
        RemoteAppRecord? updated = null;

        await _state.UpdateAsync<RemoteAppStateDocument>(_paths.RemoteAppsStateFile, document =>
        {
            var record = document.Apps.FirstOrDefault(app =>
                string.Equals(app.Id, appId, StringComparison.Ordinal));

            if (record is null) return document;

            mutate(record);
            updated = record;
            return document;
        }, ct).ConfigureAwait(false);

        return updated;
    }

    /// <summary>
    /// 递归复制包内容。
    ///
    /// 不用 <c>Directory.Move</c> 直接搬用户目录：源可能在不同分区/挂载点，
    /// 跨设备 move 会抛 IOException。复制到暂存区再 move，路径就都在 userData 下了。
    /// </summary>
    private static async Task CopyDirectoryAsync(string source, string destination, CancellationToken ct)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.GetFiles(source))
        {
            ct.ThrowIfCancellationRequested();

            var target = Path.Combine(destination, Path.GetFileName(file));
            await using var input = File.OpenRead(file);
            await using var output = File.Create(target);
            await input.CopyToAsync(output, ct).ConfigureAwait(false);
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            ct.ThrowIfCancellationRequested();

            await CopyDirectoryAsync(directory, Path.Combine(destination, Path.GetFileName(directory)), ct)
                .ConfigureAwait(false);
        }
    }

    private static InstalledRemoteAppDto ToDto(RemoteAppRecord record) => new(
        record.Id,
        record.FederationName,
        record.Guid,
        record.ActiveVersion,
        record.PreviousVersion,
        record.InstallRoot,
        $"/remotes/{record.Id}/remoteEntry.js",
        record.Manifest,
        record.Enabled,
        record.InstalledAt,
        record.UpdatedAt);

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // 暂存区残留由下次启动清理，不影响本次结果
        }
    }
}

/// <summary>
/// 目录/文件名的白名单化。
///
/// 清单里的 id 与 version 会直接变成磁盘路径，正则校验只是第一道闸——
/// 这里再兜一层，确保任何字符都不可能构成 <c>..</c> 或路径分隔符。
/// </summary>
internal static class Segments
{
    public static string Sanitize(string value, string field)
    {
        var buffer = new System.Text.StringBuilder(value.Length);

        foreach (var ch in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-') buffer.Append(ch);
        }

        var result = buffer.ToString().Trim('.', '-', '_');

        if (result.Length == 0)
        {
            throw new InstallException($"{field} 无法转换为安全的目录名：{value}");
        }

        return result.Length > 64 ? result[..64] : result;
    }
}
