using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Permissions;

/// <summary>一次权限确认要展示给用户的全部信息。</summary>
/// <param name="SubjectId">请求方标识：微应用 id，宿主自己用 <c>host</c>。</param>
/// <param name="SubjectName">给人看的名字，例如「设计助手」。</param>
/// <param name="Kind">要什么权限。</param>
/// <param name="Reason">为什么现在要——空泛的「需要权限」不会让人做出判断。</param>
public sealed record PermissionPromptRequest(
    string SubjectId,
    string SubjectName,
    PermissionKind Kind,
    string Reason);

/// <summary>
/// 权限确认的 UI 抽象。
///
/// 抽成接口不是为了将来换实现，而是为了让 <see cref="PermissionService"/>
/// 不依赖 Avalonia：它会被桥接层、安装器、后台任务调用，那些地方大多不在 UI 线程上。
/// </summary>
public interface IPermissionPrompt
{
    Task<bool> AskAsync(PermissionPromptRequest request, CancellationToken ct = default);
}

/// <summary>
/// 权限判定中心。
///
/// 三条规则，缺一不可：
/// 1. **声明制**——微应用必须先在 manifest 里列出该权限，否则连问都不问，直接拒绝；
/// 2. **逐次确认**——未授权时弹一次原生对话框，用户的选择写进账本，跨会话有效；
/// 3. **拒绝即终态**——用户拒绝过就不再骚扰，只有设置页里手动改回来才会重新询问。
///
/// 为什么不缓存到内存里：宿主是单进程，但一处缓存就意味着「设置页撤销权限」
/// 要额外通知所有缓存持有者，等于凭空造一个失效问题。每次读盘（有 <see cref="PermissionStore"/>
/// 的串行锁保护）足够快，也永远和用户看到的账本一致。
/// </summary>
public sealed class PermissionService
{
    /// <summary>宿主自身操作使用的主体标识。</summary>
    public const string HostSubject = "host";

    private readonly PermissionStore _store;
    private readonly IPermissionPrompt _prompt;

    public PermissionService(PermissionStore store, IPermissionPrompt prompt)
    {
        _store = store;
        _prompt = prompt;
    }

    /// <summary>
    /// 微应用入口：先看 manifest 有没有声明，再看账本，最后才问用户。
    /// </summary>
    /// <param name="declaredTags">manifest.permissions 原文，不做预过滤——未知 tag 在这里被忽略。</param>
    public async Task<bool> EnsureDeclaredAsync(
        string subjectId,
        string subjectName,
        IReadOnlyCollection<string>? declaredTags,
        PermissionKind kind,
        string reason,
        CancellationToken ct = default)
    {
        if (!IsDeclared(declaredTags, kind)) return false;

        return await EnsureAsync(subjectId, subjectName, kind, reason, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 宿主自身入口（没有 manifest 可依）。同样是「问一次、记住」。
    /// </summary>
    public Task<bool> EnsureHostAsync(PermissionKind kind, string reason, CancellationToken ct = default) =>
        EnsureAsync(HostSubject, "宿主", kind, reason, ct);

    /// <summary>
    /// 不看声明、直接问用户。
    ///
    /// 只给设置页这类「用户主动来授权」的场景用。微应用一律走
    /// <see cref="EnsureDeclaredAsync"/>——否则安装包只要在运行时随手调一下这个方法，
    /// 就能绕开 manifest 声明这道闸。
    /// </summary>
    public async Task<bool> EnsureAsync(
        string subjectId,
        string subjectName,
        PermissionKind kind,
        string reason,
        CancellationToken ct = default)
    {
        var verdict = await _store.GetAsync(subjectId, kind, ct).ConfigureAwait(false);

        switch (verdict)
        {
            case PermissionVerdict.Granted:
                return true;

            case PermissionVerdict.Denied:
                return false;
        }

        var allowed = await _prompt
            .AskAsync(new PermissionPromptRequest(subjectId, subjectName, kind, reason), ct)
            .ConfigureAwait(false);

        await _store
            .SetAsync(subjectId, kind, allowed ? PermissionVerdict.Granted : PermissionVerdict.Denied, ct)
            .ConfigureAwait(false);

        return allowed;
    }

    private static bool IsDeclared(IReadOnlyCollection<string>? declaredTags, PermissionKind kind)
    {
        if (declaredTags is null) return false;

        var tag = kind.ToTag();
        foreach (var declared in declaredTags)
        {
            if (string.Equals(declared, tag, System.StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>卸载微应用时连它的授权一起清掉，避免 id 复用时继承上一份信任。</summary>
    public Task ForgetAsync(string subjectId, CancellationToken ct = default) =>
        _store.ForgetAsync(subjectId, ct);
}
