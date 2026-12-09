using System;

namespace Kiriyama.AgentDesktop.Bridge;

/// <summary>
/// 桥调用结果。和 TS 侧的 <c>FsResult</c> / <c>ShellResult</c> 同形状——
/// 成功带 value，失败带一个稳定的 code 加一句人话 message，调用方只按 code 分支。
/// </summary>
public readonly record struct BridgeOutcome(bool Ok, object? Value, string? Code, string? Message)
{
    public static BridgeOutcome Success(object? value) => new(true, value, null, null);

    public static BridgeOutcome Failure(string code, string message) => new(false, null, code, message);
}

/// <summary>
/// 宿主侧的可预期失败。抛出去由 <c>BridgeServer</c> 统一翻成 <see cref="BridgeOutcome"/>，
/// 不要在各个方法里手写 error 对象——错误码集合必须只有一处定义。
/// </summary>
public sealed class HostException : Exception
{
    public string Code { get; }

    public HostException(string code, string message) : base(message) => Code = code;

    public static HostException InvalidPath(string detail) => new("invalid_path", detail);

    public static HostException NotFound(string detail) => new("not_found", detail);

    public static HostException AlreadyExists(string detail) => new("already_exists", detail);

    public static HostException PermissionDenied(string detail) => new("permission_denied", detail);

    public static HostException NoActiveProject(string detail) => new("no_active_project", detail);
}
