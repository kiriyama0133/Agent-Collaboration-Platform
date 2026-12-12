using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maf.Native;

/// <summary>
/// 跨 N-API 边界只传 JSON 字符串：值类型/字符串能安全往返，而
/// JS 对象的句柄在回调作用域关闭后就失效，不能留到下一个回调里再用。
/// </summary>
internal static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string? json)
        => string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, Options);

    /// <summary>成功信封。<c>value</c> 为 null 时也保留字段，避免调用方要区分「没有」和「没这个键」。</summary>
    public static string Ok(object? value) => JsonSerializer.Serialize(new Envelope(true, value, null), Options);

    public static string Fail(string code, string message)
        => JsonSerializer.Serialize(new Envelope(false, null, new ErrorBody(code, message)), Options);

    private sealed record Envelope(bool Ok, object? Value, ErrorBody? Error);

    private sealed record ErrorBody(string Code, string Message);
}
