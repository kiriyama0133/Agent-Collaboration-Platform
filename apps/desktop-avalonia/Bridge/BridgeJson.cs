using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kiriyama.AgentDesktop.Bridge;

/// <summary>
/// 桥接层的 JSON 约定。
///
/// 只有一处定义：命名策略、null 处理、枚举都集中在这里。分散到每个 handler 里
/// 各写一份 <c>JsonSerializerOptions</c>，第一次「某个方法返回的字段名是 PascalCase」
/// 就会变成前端一个下午的排查。
/// </summary>
internal static class BridgeJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static T Read<T>(JsonNode? parameters) where T : new()
    {
        if (parameters is null) return new T();

        return parameters.Deserialize<T>(Options) ?? new T();
    }

    public static string? Text(JsonNode? parameters, string property)
    {
        var node = parameters?[property];
        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    public static bool Flag(JsonNode? parameters, string property, bool fallback = false)
    {
        var node = parameters?[property];
        return node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : fallback;
    }

    public static JsonObject? Object(JsonNode? parameters, string property) => parameters?[property] as JsonObject;

    public static JsonArray? Array(JsonNode? parameters, string property) => parameters?[property] as JsonArray;
}
