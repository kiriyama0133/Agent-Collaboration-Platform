namespace Maf.Agent.Application;

/// <summary>
/// 轻量结构化解析结果容器：显式表达成功值或失败原因，替代静默返回 null。
/// </summary>
public readonly record struct ParseResult<T>(bool IsSuccess, T? Value, string? Error)
{
    public static ParseResult<T> Ok(T value) => new(true, value, null);
    public static ParseResult<T> Fail(string error) => new(false, default, error);
}
