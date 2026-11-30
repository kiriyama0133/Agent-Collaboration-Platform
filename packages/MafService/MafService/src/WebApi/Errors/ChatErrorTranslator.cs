using System.ClientModel;
using System.Data.Common;
using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using MafService.Application.Exceptions;
using Microsoft.AspNetCore.SignalR;

namespace MafService.WebApi.Errors;

/// <summary>下发给客户端的错误契约：<c>Code</c> 供前端本地化，<c>Message</c> 是可直接展示的兜底文案.</summary>
public sealed record ErrorPayload(string Code, string Message);

/// <summary>
/// 把底层异常收敛成一句人能看懂的话。原始异常（模型服务返回的 402/401 原文、Npgsql 堆栈）
/// 只写日志，不上屏 —— 它们对使用者没有任何操作价值.
/// </summary>
public static partial class ChatErrorTranslator
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    public static HubException ToHubException(Exception exception)
        => new(JsonSerializer.Serialize(Translate(exception), WireOptions));

    public static ErrorPayload Translate(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var ex = Unwrap(exception);
        var text = ex.Message;
        var status = StatusOf(ex, text);

        if (ex is AiProviderNotConfiguredException notConfigured)
        {
            return new("ai_not_configured", notConfigured.Message);
        }

        // 402 / insufficient_balance 优先于其它分支：OpenAI 兼容服务把它也算作 invalid_request_error
        if (ContainsAny(text, "insufficient_balance", "insufficient balance", "insufficient_quota", "exceeded your current quota") || status == 402)
        {
            return new("ai_insufficient_balance", "模型服务账户余额不足，请到服务商控制台充值，或在设置里更换 API Key");
        }

        if (ContainsAny(text, "rate_limit", "rate limit", "too many requests") || status == 429)
        {
            return new("ai_rate_limited", "请求过于频繁或已达配额上限，请稍后再试");
        }

        if (ContainsAny(text, "invalid api key", "incorrect api key", "invalid_api_key", "unauthorized") || status == 401)
        {
            return new("ai_invalid_api_key", "API Key 无效或已失效，请在设置里重新填写");
        }

        if (status == 403)
        {
            return new("ai_forbidden", "该 API Key 无权访问所选模型，请检查账号权限或模型 ID");
        }

        if (ContainsAny(text, "model_not_found", "no such model", "unknown model", "does not exist") || status == 404)
        {
            return new("ai_model_not_found", "模型不存在或接口地址不正确，请检查设置里的模型 ID 与 Base URL");
        }

        if (ContainsAny(text, "context_length_exceeded", "maximum context length"))
        {
            return new("ai_context_too_long", "对话已超出模型的上下文上限，请新建一个会话继续");
        }

        if (ContainsAny(text, "invalid_request_error") || status == 400)
        {
            return new("ai_bad_request", "模型服务拒绝了本次请求，请检查模型 ID、输入内容或参数设置");
        }

        if (status is 408 or 504 || ex is TimeoutException or TaskCanceledException)
        {
            return new("ai_timeout", "模型服务响应超时，请稍后重试");
        }

        if (ex is DbException database)
        {
            return TranslateDatabase(database);
        }

        if (ex is HttpRequestException or SocketException)
        {
            return TranslateNetwork(text);
        }

        if (ex is InputValidationException)
        {
            return new("invalid_input", text);
        }

        // 用例/Hub 自己抛的契约异常（如「会话不存在」）文案本身就是给人看的，直接下传
        if (ex is HubException hub)
        {
            return new("server_error", hub.Message);
        }

        return new("unknown", "服务暂时不可用，请稍后重试");
    }

    private static ErrorPayload TranslateDatabase(DbException exception)
    {
        var text = exception.ToString();

        return ContainsAny(
            text,
            "connection refused",
            "could not connect",
            "failed to connect",
            "exception while connecting",
            "nodename nor servname",
            "no such host",
            "timeout expired")
            ? new("database_unavailable", "数据库连接失败，请确认 PostgreSQL 已启动并已应用迁移")
            : new("database_error", "数据库操作失败，请稍后重试");
    }

    private static ErrorPayload TranslateNetwork(string text)
        => ContainsAny(text, "name or service not known", "nodename nor servname", "no such host", "dns")
            ? new("network_unreachable", "无法解析模型服务地址，请检查设置里的 Base URL")
            : new("network_unreachable", "无法连接模型服务，请检查网络与 Base URL");

    private static Exception Unwrap(Exception exception)
        => exception is AggregateException { InnerExceptions.Count: 1 } aggregate && aggregate.InnerException is { } inner
            ? Unwrap(inner)
            : exception;

    /// <summary>状态码先看 SDK 的强类型异常，再退回从 "HTTP 402" 这类文本里抓.</summary>
    private static int? StatusOf(Exception exception, string text)
    {
        if (exception is ClientResultException clientResult)
        {
            return clientResult.Status;
        }

        var match = HttpStatusPattern().Match(text);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"HTTP\s+(\d{3})", RegexOptions.IgnoreCase)]
    private static partial Regex HttpStatusPattern();
}
