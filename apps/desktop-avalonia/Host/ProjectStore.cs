using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>项目清单里的一条记录。<c>Path</c> 只在宿主侧存在，渲染进程只拿 <see cref="Id"/>。</summary>
public sealed class ProjectRecord
{
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public string Path { get; init; } = "";

    public string CreatedAt { get; init; } = "";
}

/// <summary>
/// 项目清单：JSON 文件里只存「这个项目指向哪个文件夹」。
///
/// 换掉了 Electron 侧的 SQLite——这里没有并发写、没有查询需求，一张表换成一个文件，
/// 少一个原生依赖（SQLite 原生库在 AOT 下还要额外配置）。
/// 写入走 tmp + rename，避免进程在写到一半时被杀留下半个 JSON。
/// </summary>
public sealed class ProjectStore
{
    private readonly AppPaths _paths;
    private readonly WindowBridge _bridge;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<ProjectRecord>? _cache;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ProjectStore(AppPaths paths, WindowBridge bridge)
    {
        _paths = paths;
        _bridge = bridge;
    }

    /// <summary>项目 id → 真实目录。查不到必须返回 null，绝不猜路径。</summary>
    public async Task<string?> ResolveDirectoryAsync(string? projectId)
    {
        if (string.IsNullOrWhiteSpace(projectId)) return null;

        var all = await LoadAsync();
        return all.FirstOrDefault(p => p.Id == projectId)?.Path;
    }

    public async Task<List<ProjectRecord>> LoadAsync()
    {
        if (_cache is not null) return _cache;

        await _gate.WaitAsync();
        try
        {
            if (_cache is not null) return _cache;

            if (!File.Exists(_paths.ProjectsFile))
            {
                _cache = [];
                return _cache;
            }

            var text = await File.ReadAllTextAsync(_paths.ProjectsFile);
            _cache = JsonSerializer.Deserialize<List<ProjectRecord>>(text, ReadOptions) ?? [];
            // 记录里指向的目录可能已经被用户挪走，但清单本身仍然有效——不在这里剔除，
            // 让 fs 在真正访问时给出 not_found，用户能知道是哪一个项目失效了。
            return _cache;
        }
        catch (JsonException)
        {
            // 手改坏了就当没有，不要因为一个坏文件让整个应用起不来
            _cache = [];
            return _cache;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>新建项目：弹系统目录选择框，同一个目录再选一次是「打开」而不是「再建一个」。</summary>
    public async Task<ProjectRecord?> CreateAsync(string name)
    {
        var directory = await _bridge.PickDirectoryAsync("选择项目文件夹");
        if (string.IsNullOrEmpty(directory)) return null;

        await _gate.WaitAsync();
        try
        {
            var all = _cache ?? await LoadAsync();

            var existing = all.FirstOrDefault(p =>
                string.Equals(p.Path, directory, StringComparison.Ordinal));
            if (existing is not null) return existing;

            var record = new ProjectRecord
            {
                Id = NewId(),
                Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar)) : name.Trim(),
                Path = directory,
                CreatedAt = DateTimeOffset.UtcNow.ToString("O"),
            };

            var next = all.Append(record).ToList();
            await SaveAsync(next);
            _cache = next;
            return record;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RenameAsync(string id, string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return false;

        await _gate.WaitAsync();
        try
        {
            var all = _cache ?? await LoadAsync();
            var index = all.FindIndex(p => p.Id == id);
            if (index < 0) return false;

            all[index] = new ProjectRecord
            {
                Id = all[index].Id,
                Name = trimmed,
                Path = all[index].Path,
                CreatedAt = all[index].CreatedAt,
            };

            await SaveAsync(all);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>只删记录：文件夹是用户的，应用无权删除。</summary>
    public async Task<bool> RemoveAsync(string id)
    {
        await _gate.WaitAsync();
        try
        {
            var all = _cache ?? await LoadAsync();
            var next = all.Where(p => p.Id != id).ToList();
            if (next.Count == all.Count) return false;

            await SaveAsync(next);
            _cache = next;
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveAsync(List<ProjectRecord> records)
    {
        Directory.CreateDirectory(_paths.Root);

        var node = new JsonArray();
        foreach (var record in records)
        {
            node.Add(new JsonObject
            {
                ["id"] = record.Id,
                ["name"] = record.Name,
                ["path"] = record.Path,
                ["createdAt"] = record.CreatedAt,
            });
        }

        var tmp = _paths.ProjectsFile + ".tmp";
        await File.WriteAllTextAsync(tmp, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _paths.ProjectsFile, overwrite: true);
    }

    private static string NewId() => "p_" + Guid.NewGuid().ToString("N")[..12];
}
