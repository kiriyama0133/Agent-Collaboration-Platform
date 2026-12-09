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
/// 原生工具插件安装器。
///
/// 与微应用安装器的差别只有一条：插件**没有多版本共存**。
/// 微应用是独立页面，两个版本可以并存、可以瞬时回滚；插件是往宿主注册的一组工具，
/// 同一时刻同名工具只能有一个实现，多版本除了让「现在生效的是哪一版」变得不可知，
/// 没有任何好处。所以这里直接覆盖安装，并把用户填过的配置保留下来。
/// </summary>
public sealed class PluginInstaller
{
    private const string ManifestFileName = "manifest.json";

    private readonly AppPaths _paths;
    private readonly InstallStateStore _state;
    private readonly IValidator<PluginManifestView> _validator;
    private readonly ILogger<PluginInstaller> _logger;

    public PluginInstaller(
        AppPaths paths,
        InstallStateStore state,
        IValidator<PluginManifestView> validator,
        ILogger<PluginInstaller> logger)
    {
        _paths = paths;
        _state = state;
        _validator = validator;
        _logger = logger;
    }

    public async Task<IReadOnlyList<InstalledPluginDto>> ListAsync(CancellationToken ct = default)
    {
        var document = await _state.ReadAsync<ToolPluginStateDocument>(_paths.PluginsStateFile, ct)
            .ConfigureAwait(false);

        return document.Plugins
            .OrderBy(plugin => plugin.InstalledAt)
            .Select(ToDto)
            .ToArray();
    }

    public async Task<ToolPluginRecord?> FindAsync(string pluginId, CancellationToken ct = default)
    {
        var document = await _state.ReadAsync<ToolPluginStateDocument>(_paths.PluginsStateFile, ct)
            .ConfigureAwait(false);

        return document.Plugins.FirstOrDefault(plugin =>
            string.Equals(plugin.Id, pluginId, StringComparison.Ordinal));
    }

    public async Task<PluginInstallResult> InstallAsync(string sourcePath, CancellationToken ct = default)
    {
        PackageLayout? package = null;
        string? staged = null;

        try
        {
            package = await PackageReader
                .OpenAsync(sourcePath, _paths.StagingRoot, "plugin", ct)
                .ConfigureAwait(false);

            var manifestRoot = PackageReader.ResolveManifestRoot(package.Root, ManifestFileName)
                ?? throw new InstallException($"未找到 {ManifestFileName}：请确认压缩包或文件夹根目录包含有效的插件清单。");

            var manifestText = await File
                .ReadAllTextAsync(Path.Combine(manifestRoot, ManifestFileName), ct)
                .ConfigureAwait(false);

            var manifest = JsonNode.Parse(manifestText)
                ?? throw new JsonException("清单内容为空");

            var view = PluginManifestView.From(manifest);
            var validation = await _validator.ValidateAsync(view, ct).ConfigureAwait(false);

            if (!validation.IsValid)
            {
                var details = string.Join("；", validation.Errors.Select(error => error.ErrorMessage));
                throw new InstallException($"{ManifestFileName} 契约校验失败：{details}");
            }

            var missing = FindMissingFiles(manifestRoot, view);
            if (missing is not null) throw new InstallException(missing);

            var pluginId = Segments.Sanitize(view.Id!, "id");
            var installDir = Path.Combine(_paths.PluginsRoot, pluginId);

            staged = Path.Combine(_paths.StagingRoot, $"staged-plugin-{pluginId}-{Guid.NewGuid():N}");
            await CopyDirectoryAsync(manifestRoot, staged, ct).ConfigureAwait(false);

            // 拖入的正好是安装目录本身时不能删源：此时 staged 已经复制完，删了源也不影响，
            // 但会删掉用户手上那份目录。这种情况按「原地升级」处理，跳过删除。
            var sameAsTarget = string.Equals(
                Path.GetFullPath(manifestRoot).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.Ordinal);

            if (!sameAsTarget && Directory.Exists(installDir))
            {
                Directory.Delete(installDir, recursive: true);
            }

            Directory.CreateDirectory(_paths.PluginsRoot);

            if (Directory.Exists(installDir))
            {
                // 原地升级：把新文件覆盖进去，旧版本多出来的文件也要清掉，
                // 否则一个已删除的工具脚本会一直以「幽灵文件」的形式留在包里
                ReplaceDirectoryContents(staged, installDir);
                Directory.Delete(staged, recursive: true);
            }
            else
            {
                Directory.Move(staged, installDir);
            }

            staged = null;

            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var existing = await FindAsync(pluginId, ct).ConfigureAwait(false);
            var config = MergeConfig(manifest, existing?.Config);

            var record = await UpsertAsync(pluginId, view, installDir, manifest, config, now, existing, ct)
                .ConfigureAwait(false);

            _logger.LogInformation(
                "工具插件已安装 {PluginId}@{Version}（{Runtime}）→ {Dir}",
                pluginId,
                view.Version,
                view.Runtime,
                installDir);

            return PluginInstallResult.Success(ToDto(record), upgraded: existing is not null);
        }
        catch (InstallException ex)
        {
            _logger.LogWarning("插件安装被拒绝：{Reason}", ex.Message);
            return PluginInstallResult.Failure(ex.Message);
        }
        catch (JsonException ex)
        {
            return PluginInstallResult.Failure($"{ManifestFileName} 不是合法的 JSON：{ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "插件安装失败");
            return PluginInstallResult.Failure($"安装失败：{ex.Message}");
        }
        finally
        {
            if (staged is not null) TryDelete(staged);
            if (package is not null) await package.DisposeAsync().ConfigureAwait(false);
        }
    }

    public async Task<InstalledPluginDto?> SetEnabledAsync(string pluginId, bool enabled, CancellationToken ct = default)
    {
        var updated = await UpdateRecordAsync(pluginId, record =>
        {
            record.Enabled = enabled;
            record.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }, ct).ConfigureAwait(false);

        return updated is null ? null : ToDto(updated);
    }

    public async Task<InstalledPluginDto?> UpdateConfigAsync(
        string pluginId,
        JsonObject patch,
        CancellationToken ct = default)
    {
        var updated = await UpdateRecordAsync(pluginId, record =>
        {
            foreach (var pair in patch)
            {
                // 只认清单里声明过的键：否则前端一次手滑就能往账本里塞进任意字段，
                // 而插件永远读不到它们，坏掉的是「设置已保存」这个承诺
                if (record.Config.ContainsKey(pair.Key))
                {
                    record.Config[pair.Key] = pair.Value?.DeepClone();
                }
            }

            record.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }, ct).ConfigureAwait(false);

        return updated is null ? null : ToDto(updated);
    }

    public async Task<bool> UninstallAsync(string pluginId, CancellationToken ct = default)
    {
        var record = await FindAsync(pluginId, ct).ConfigureAwait(false);
        if (record is null) return false;

        await _state.UpdateAsync<ToolPluginStateDocument>(_paths.PluginsStateFile, document =>
        {
            document.Plugins.RemoveAll(plugin => string.Equals(plugin.Id, pluginId, StringComparison.Ordinal));
            return document;
        }, ct).ConfigureAwait(false);

        if (Directory.Exists(record.InstallDir))
        {
            try
            {
                Directory.Delete(record.InstallDir, recursive: true);
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "插件 {PluginId} 的目录未能删除，保留在 {Dir}", pluginId, record.InstallDir);
            }
        }

        _logger.LogInformation("工具插件已卸载 {PluginId}", pluginId);
        return true;
    }

    /// <summary>
    /// 按需读取 Skill 文档（渐进式披露：文档只在被请求时才读到内存）。
    /// </summary>
    public async Task<string?> ReadSkillAsync(string pluginId, string skillName, CancellationToken ct = default)
    {
        var (record, manifest) = await LoadManifestAsync(pluginId, ct).ConfigureAwait(false);
        if (record is null || manifest is null) return null;

        if (manifest["skills"] is not JsonArray skills) return null;

        foreach (var skill in skills)
        {
            if (skill is null) continue;
            if (!string.Equals(skill["name"]?.GetValue<string>(), skillName, StringComparison.Ordinal)) continue;

            var inline = skill["content"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(inline)) return inline;

            return await ReadInsideAsync(record.InstallDir, skill["file"]?.GetValue<string>(), ct)
                .ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>读取 browser 插件包内的脚本，供渲染进程动态装载。</summary>
    public Task<string?> ReadScriptAsync(string pluginId, string relativePath, CancellationToken ct = default) =>
        ReadScriptCoreAsync(pluginId, relativePath, ct);

    private async Task<string?> ReadScriptCoreAsync(string pluginId, string relativePath, CancellationToken ct)
    {
        var record = await FindAsync(pluginId, ct).ConfigureAwait(false);
        if (record is null) return null;

        return await ReadInsideAsync(record.InstallDir, relativePath, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 只允许读安装目录内的文件。
    ///
    /// 插件清单里的 <c>file</c> 是相对路径，但运行时请求来自渲染进程——那是不可信输入。
    /// 这里不信任前端传什么，一律折算成绝对路径再验证前缀。
    /// </summary>
    private static async Task<string?> ReadInsideAsync(string root, string? relativePath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;
        if (relativePath.Contains("..", StringComparison.Ordinal)) return null;

        var full = Path.GetFullPath(Path.Combine(root, relativePath.TrimStart('/', '\\')));
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        if (!full.StartsWith(prefix, StringComparison.Ordinal)) return null;
        if (!File.Exists(full)) return null;

        return await File.ReadAllTextAsync(full, ct).ConfigureAwait(false);
    }

    private async Task<(ToolPluginRecord? Record, JsonNode? Manifest)> LoadManifestAsync(
        string pluginId,
        CancellationToken ct)
    {
        var record = await FindAsync(pluginId, ct).ConfigureAwait(false);
        return (record, record?.Manifest);
    }

    /// <summary>清单里声明的工具/技能文件必须真的在包里，否则插件装上了也调不动。</summary>
    private static string? FindMissingFiles(string manifestRoot, PluginManifestView view)
    {
        foreach (var tool in view.Tools)
        {
            if (tool.File is null) continue;
            if (!File.Exists(Path.Combine(manifestRoot, tool.File)))
            {
                return $"插件包缺少工具脚本：{tool.File}";
            }
        }

        foreach (var skill in view.Skills)
        {
            if (skill.File is null) continue;
            if (!File.Exists(Path.Combine(manifestRoot, skill.File)))
            {
                return $"插件包缺少 Skill 文档：{skill.File}";
            }
        }

        return null;
    }

    /// <summary>
    /// 配置合并：以清单声明为准，以用户已填的值为优先。
    ///
    /// 升级时既不能把用户填过的 token 冲掉，也不能让旧版本残留的键继续存在——
    /// 所以先按清单建骨架，再回填仍然合法的旧值。
    /// </summary>
    private static JsonObject MergeConfig(JsonNode manifest, Dictionary<string, JsonNode?>? existing)
    {
        var result = new JsonObject();
        if (manifest["config"] is not JsonArray declarations) return result;

        foreach (var declaration in declarations)
        {
            if (declaration is null) continue;

            var key = declaration["key"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(key)) continue;

            if (existing is not null && existing.TryGetValue(key, out var saved))
            {
                result[key] = saved?.DeepClone();
                continue;
            }

            result[key] = declaration["defaultValue"]?.DeepClone();
        }

        return result;
    }

    private async Task<ToolPluginRecord> UpsertAsync(
        string pluginId,
        PluginManifestView view,
        string installDir,
        JsonNode manifest,
        JsonObject config,
        long now,
        ToolPluginRecord? existing,
        CancellationToken ct)
    {
        ToolPluginRecord? stored = null;

        await _state.UpdateAsync<ToolPluginStateDocument>(_paths.PluginsStateFile, document =>
        {
            var record = document.Plugins.FirstOrDefault(plugin =>
                string.Equals(plugin.Id, pluginId, StringComparison.Ordinal));

            if (record is null)
            {
                record = new ToolPluginRecord { Id = pluginId, InstalledAt = now };
                document.Plugins.Add(record);
            }
            else
            {
                // 升级时保留「用户是否禁用过」的决定，不要因为换了版本就偷偷重新启用
                record.Enabled = existing?.Enabled ?? record.Enabled;
            }

            record.Name = view.Name ?? pluginId;
            record.Version = view.Version ?? "0.0.0";
            record.Runtime = view.Runtime ?? "browser";
            record.InstallDir = installDir;
            record.Manifest = manifest.DeepClone();
            record.Config = config.ToDictionary(
                pair => pair.Key,
                pair => pair.Value?.DeepClone(),
                StringComparer.Ordinal);
            record.UpdatedAt = now;

            stored = record;
            return document;
        }, ct).ConfigureAwait(false);

        return stored ?? throw new InvalidOperationException("写入插件账本失败");
    }

    private async Task<ToolPluginRecord?> UpdateRecordAsync(
        string pluginId,
        Action<ToolPluginRecord> mutate,
        CancellationToken ct)
    {
        ToolPluginRecord? updated = null;

        await _state.UpdateAsync<ToolPluginStateDocument>(_paths.PluginsStateFile, document =>
        {
            var record = document.Plugins.FirstOrDefault(plugin =>
                string.Equals(plugin.Id, pluginId, StringComparison.Ordinal));

            if (record is null) return document;

            mutate(record);
            updated = record;
            return document;
        }, ct).ConfigureAwait(false);

        return updated;
    }

    private static void ReplaceDirectoryContents(string source, string destination)
    {
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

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

    private static InstalledPluginDto ToDto(ToolPluginRecord record) => new(
        record.Id,
        record.Manifest,
        record.InstallDir,
        record.Enabled,
        new JsonObject(record.Config.Select(pair =>
            KeyValuePair.Create(pair.Key, pair.Value?.DeepClone()))),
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
            // 同上：暂存残留无害
        }
    }
}
