using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 本机设置的持久化。
///
/// 只做一件事：把前端传来的分组原样落盘，再原样读回。**不复制默认值、不复制 clamp 规则**——
/// 那些权威在 `@agent/platform/schema`（<c>mergeAppSettings</c>）。宿主换过一次实现
/// （Electron 的 SQLite → 这里的 JSON），每换一次就把边界值抄一遍，迟早和前端对不上。
///
/// 唯一需要在这里读的，是命令执行的边界（<see cref="ReadShellLimitsAsync"/>）：
/// 执行发生在宿主的进程里，那个边界必须是宿主说了算。
/// </summary>
public sealed class SettingsStore
{
    private readonly AppPaths _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private JsonObject? _cache;

    public SettingsStore(AppPaths paths) => _paths = paths;

    public async Task<JsonObject> GetAsync()
    {
        await _gate.WaitAsync();
        try
        {
            return (JsonObject)LoadUnlocked().DeepClone();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 按组合并后落盘，返回合并结果。组内也做浅合并——前端某次只带组里的一个字段时，
    /// 组级整体替换会把同组的其它字段冲掉。
    /// </summary>
    public async Task<JsonObject> UpdateAsync(JsonObject patch)
    {
        await _gate.WaitAsync();
        try
        {
            var current = LoadUnlocked();

            foreach (var group in patch)
            {
                if (group.Value is JsonObject incoming && current[group.Key] is JsonObject existing)
                {
                    foreach (var field in incoming)
                    {
                        existing[field.Key] = field.Value?.DeepClone();
                    }

                    continue;
                }

                current[group.Key] = group.Value?.DeepClone();
            }

            await SaveUnlockedAsync(current);
            return (JsonObject)current.DeepClone();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 命令执行的边界。缺失或非法一律回落到默认值——这里的值直接决定超时和输出截断，
    /// 不能让一个被手改坏的设置文件把执行拖死。
    /// </summary>
    public async Task<ShellLimits> ReadShellLimitsAsync()
    {
        var all = await GetAsync();
        var shell = all["shell"] as JsonObject;

        var maxTimeout = ClampInt(shell?["maxTimeoutSeconds"], 10, 165, ShellLimits.Default.MaxTimeoutSeconds);
        var defaultTimeout = Math.Min(
            ClampInt(shell?["defaultTimeoutSeconds"], 5, 150, ShellLimits.Default.DefaultTimeoutSeconds),
            maxTimeout);

        return new ShellLimits(
            defaultTimeout,
            maxTimeout,
            ClampInt(shell?["maxOutputChars"], 1_000, 100_000, ShellLimits.Default.MaxOutputChars));
    }

    private JsonObject LoadUnlocked()
    {
        if (_cache is not null) return _cache;

        try
        {
            if (!File.Exists(_paths.SettingsFile))
            {
                _cache = new JsonObject();
                return _cache;
            }

            var text = File.ReadAllText(_paths.SettingsFile);
            _cache = JsonNode.Parse(text) as JsonObject ?? new JsonObject();
            return _cache;
        }
        catch (Exception)
        {
            // 手改坏了就当没有：设置读不出来不该让应用起不来
            _cache = new JsonObject();
            return _cache;
        }
    }

    private async Task SaveUnlockedAsync(JsonObject value)
    {
        Directory.CreateDirectory(_paths.Root);

        var tmp = _paths.SettingsFile + ".tmp";
        await File.WriteAllTextAsync(tmp, value.ToJsonString());
        File.Move(tmp, _paths.SettingsFile, overwrite: true);

        _cache = value;
    }

    private static int ClampInt(JsonNode? node, int min, int max, int fallback)
    {
        if (node is null) return fallback;

        try
        {
            var value = node.GetValue<double>();
            if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;

            return Math.Min(Math.Max((int)Math.Round(value), min), max);
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}

/// <summary>命令执行的边界，字段与 TS 侧的 <c>ShellLimits</c> 一致。</summary>
public readonly record struct ShellLimits(int DefaultTimeoutSeconds, int MaxTimeoutSeconds, int MaxOutputChars)
{
    public static readonly ShellLimits Default = new(60, 120, 32_000);
}
