using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 把模型给的原始 JSON 绑成强类型参数，并给出可读的失败消息。
///
/// 为什么不直接把 <c>JsonException</c> 抛给模型：那条消息是
/// <c>"The JSON value could not be converted to System.Int32. Path: $.limit"</c>，
/// 模型看不懂「Path: $.limit」这种表达，但它看得懂「参数 limit 不是整数」。
/// </summary>
internal static class ToolArguments
{
    public static TArgs Bind<TArgs>(JsonNode? arguments, string toolName, IReadOnlyList<string> required)
        where TArgs : class
        => (TArgs)Bind(typeof(TArgs), arguments, toolName, required);

    /// <summary>非泛型入口：特性式工具在编译期拿不到参数类型，只能按 <see cref="Type"/> 绑。</summary>
    public static object Bind(Type argumentsType, JsonNode? arguments, string toolName, IReadOnlyList<string> required)
    {
        var payload = arguments ?? new JsonObject();

        if (payload is not JsonObject node)
        {
            throw new AgentToolException($"工具 \"{toolName}\" 的参数必须是 JSON 对象。");
        }

        foreach (var key in required)
        {
            if (!node.ContainsKey(key) || node[key] is null)
            {
                throw new AgentToolException($"工具 \"{toolName}\" 缺少必填参数：{key}");
            }
        }

        try
        {
            return node.Deserialize(argumentsType, ToolSchema.SerializerOptions)
                ?? throw new AgentToolException($"工具 \"{toolName}\" 的参数不是有效的对象。");
        }
        catch (JsonException ex)
        {
            throw new AgentToolException(
                $"工具 \"{toolName}\" 的参数不合法：{Readable(ex.Message)}", ex);
        }
    }

    /// <summary>把 STJ 的 JSON 路径语法翻译成人话。只处理最常见的一种，其余原样返回。</summary>
    private static string Readable(string message) =>
        message.Contains("Path: $.", StringComparison.Ordinal)
            ? message.Replace("Path: $.", "字段 ", StringComparison.Ordinal)
            : message;
}
