using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Permissions;

/// <summary>一次权限判定的结果。<c>Denied</c> 与「尚未询问」是两件事，不能合并。</summary>
public enum PermissionVerdict
{
    /// <summary>用户点过「允许」。</summary>
    Granted,

    /// <summary>用户点过「拒绝」。再问一次只会激怒人，直接拒绝。</summary>
    Denied,

    /// <summary>从未询问过。</summary>
    Unknown,
}

/// <summary>
/// 权限账本：<c>&lt;userData&gt;/state/permissions.json</c>。
///
/// 为什么要落盘而不是只存在内存里：微应用是长期存在的，用户对「这个应用能不能读我的文件」
/// 的决定必须跨会话有效——否则每次启动都要重新弹一遍，用户很快就学会无脑点允许，
/// 权限确认也就失去了意义。
///
/// 账本只记录**用户的决定**，不记录调用次数或调用参数。后者属于审计日志，
/// 和权限分开存，避免把敏感信息混进一个会被备份的配置里。
/// </summary>
public sealed class PermissionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _file;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public PermissionStore(string file) => _file = file;

    private sealed class Document
    {
        /// <summary>主体 → 权限 tag → "granted" / "denied"。主体是微应用 id，宿主自己用 "host"。</summary>
        public Dictionary<string, Dictionary<string, string>> Subjects { get; set; } = new(StringComparer.Ordinal);
    }

    public async Task<PermissionVerdict> GetAsync(string subject, PermissionKind kind, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var document = await ReadAsync(ct).ConfigureAwait(false);

            if (!document.Subjects.TryGetValue(subject, out var grants)) return PermissionVerdict.Unknown;
            if (!grants.TryGetValue(kind.ToTag(), out var value)) return PermissionVerdict.Unknown;

            return string.Equals(value, "granted", StringComparison.Ordinal)
                ? PermissionVerdict.Granted
                : PermissionVerdict.Denied;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetAsync(string subject, PermissionKind kind, PermissionVerdict verdict, CancellationToken ct = default)
    {
        if (verdict == PermissionVerdict.Unknown) return;

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var document = await ReadAsync(ct).ConfigureAwait(false);

            if (!document.Subjects.TryGetValue(subject, out var grants))
            {
                grants = new Dictionary<string, string>(StringComparer.Ordinal);
                document.Subjects[subject] = grants;
            }

            grants[kind.ToTag()] = verdict == PermissionVerdict.Granted ? "granted" : "denied";
            await WriteAsync(document, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>清掉某个主体的全部决定（卸载微应用时用，避免 id 被复用后继承旧授权）。</summary>
    public async Task ForgetAsync(string subject, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var document = await ReadAsync(ct).ConfigureAwait(false);

            if (document.Subjects.Remove(subject))
            {
                await WriteAsync(document, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>整本账，给设置页展示。形状直接对齐前端，不在 handler 里再翻译一次。</summary>
    public async Task<Dictionary<string, Dictionary<string, string>>> SnapshotAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var document = await ReadAsync(ct).ConfigureAwait(false);

            return document.Subjects.ToDictionary(
                pair => pair.Key,
                pair => new Dictionary<string, string>(pair.Value, StringComparer.Ordinal),
                StringComparer.Ordinal);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Document> ReadAsync(CancellationToken ct)
    {
        if (!File.Exists(_file)) return new Document();

        try
        {
            await using var stream = File.OpenRead(_file);
            return await JsonSerializer.DeserializeAsync<Document>(stream, JsonOptions, ct).ConfigureAwait(false)
                ?? new Document();
        }
        catch (JsonException)
        {
            // 账本损坏时不阻断启动：当成「什么都没授权」比让整个宿主起不来合理
            return new Document();
        }
    }

    private async Task WriteAsync(Document document, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);

        // 先写临时文件再替换：中途崩溃不会留下半截 JSON，
        // 否则下次启动会整本读不出来，等于把用户全部授权决定丢掉
        var temp = _file + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, document, JsonOptions, ct).ConfigureAwait(false);
        }

        File.Move(temp, _file, overwrite: true);
    }
}
