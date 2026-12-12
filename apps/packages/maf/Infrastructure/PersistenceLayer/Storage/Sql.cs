using System.Text.Json;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// SQL 参数与行读取的边界转换。SQLite 只有五种存储类型，跨 JSON 也就这几种：
/// Guid → 文本、时间 → unix 毫秒、bool → 0/1。
/// </summary>
internal static class Sql
{
    public static object? Value(object? value) => value switch
    {
        null => null,
        Guid id => id.ToString("D"),
        DateTime time => ToMilliseconds(time),
        DateTimeOffset offset => offset.ToUnixTimeMilliseconds(),
        bool flag => flag ? 1 : 0,
        Enum enumeration => Convert.ToInt64(enumeration),
        _ => value
    };

    public static object?[] Values(params object?[] values) => values.Select(Value).ToArray();

    public static long ToMilliseconds(DateTime value) =>
        new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    public static DateTime FromMilliseconds(long value) =>
        DateTimeOffset.FromUnixTimeMilliseconds(value).UtcDateTime;

    public static string Text(JsonElement row, string name) =>
        row.GetProperty(name).GetString() ?? string.Empty;

    public static string? TextOrNull(JsonElement row, string name)
        => row.GetProperty(name) is { ValueKind: JsonValueKind.String } property ? property.GetString() : null;

    public static long Number(JsonElement row, string name) => row.GetProperty(name).GetInt64();

    public static long? NumberOrNull(JsonElement row, string name)
        => row.GetProperty(name).ValueKind is JsonValueKind.Number ? row.GetProperty(name).GetInt64() : null;

    public static Guid? GuidOrNull(string? value) => Guid.TryParse(value, out var parsed) ? parsed : null;
}
