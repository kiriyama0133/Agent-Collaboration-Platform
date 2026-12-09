using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 从 C# 参数类型生成工具的 JSON Schema。
///
/// 用 <c>JsonSchemaExporter</c>（.NET 9 起在 BCL 里）而不是第三方库：
/// 参数类型本来就要用 <c>System.Text.Json</c> 反序列化，Schema 由同一套元数据导出，
/// 就不会出现「Schema 说 string、反序列化却按 int 读」这种错位。
/// </summary>
public static class ToolSchema
{
    /// <summary>绑定参数用的序列化设置：camelCase（与模型、与清单里的键一致）+ 反射解析器。</summary>
    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>导出 <typeparamref name="T"/> 的 JSON Schema 对象。</summary>
    public static JsonObject For<T>() => For(typeof(T));

    public static JsonObject For(Type argumentsType)
    {
        var node = JsonSchemaExporter.GetJsonSchemaAsNode(
            SerializerOptions,
            argumentsType,
            new JsonSchemaExporterOptions
            {
                // 可空注解缺失时按「不可空」处理：清单里的 required 要能真实反映参数必需性
                TreatNullObliviousAsNonNullable = true,
            });

        var schema = JsonNode.Parse(node.ToJsonString()) as JsonObject
            ?? throw new AgentToolException($"无法为 {argumentsType.Name} 生成 JSON Schema。");

        // $schema 只在 JSON Schema 文档里有意义；函数声明带着它有些端点会拒
        schema.Remove("$schema");

        // JsonSchemaExporter 不管这两件事，但模型侧很在意：
        // 1) 参数没有 description，模型只能靠字段名猜语义；
        // 2) 可选参数被写成 type: ["string","null"]，而「可选」在函数调用里本就该由
        //    不出现在 required 里表达——多一个 null 分支，严格模式端点会直接拒掉这个函数。
        Annotate(schema, argumentsType);
        CollapseNullTypes(schema);

        return schema;
    }

    /// <summary>把 <see cref="System.ComponentModel.DescriptionAttribute"/> 的文字补进 Schema。</summary>
    private static void Annotate(JsonObject schema, Type argumentsType)
    {
        if (schema["properties"] is not JsonObject properties) return;

        foreach (var property in argumentsType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var key = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
                ?? SerializerOptions.PropertyNamingPolicy?.ConvertName(property.Name)
                ?? property.Name;

            if (properties[key] is not JsonObject member) continue;
            if (member.ContainsKey("description")) continue;

            var description = property.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()?.Description;
            if (!string.IsNullOrWhiteSpace(description)) member["description"] = description;
        }
    }

    /// <summary>
    /// 去掉 <c>type</c> 里的 <c>null</c> 分支。<c>["string","null"]</c> → <c>"string"</c>，
    /// <c>["integer","null"]</c> → <c>"integer"</c>。其余联合类型原样保留——那可能是真联合。
    /// </summary>
    private static void CollapseNullTypes(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["type"] is JsonArray types)
                {
                    var kept = types
                        .Where(item => item is not JsonValue value || !value.TryGetValue<string>(out var name) || name != "null")
                        .ToArray();

                    if (kept.Length == 1 && kept[0] is JsonValue single && single.TryGetValue<string>(out var only))
                    {
                        obj["type"] = only;
                    }
                    else if (kept.Length > 0)
                    {
                        obj["type"] = new JsonArray(kept.Select(item => item?.DeepClone()).ToArray());
                    }
                }

                foreach (var pair in obj.ToList())
                {
                    if (pair.Value is not null) CollapseNullTypes(pair.Value);
                }

                break;

            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null) CollapseNullTypes(item);
                }

                break;
        }
    }

    /// <summary>取出 Schema 里的必填字段名。绑定参数时先按它检查，报错比反序列化异常好读。</summary>
    internal static IReadOnlyList<string> RequiredKeys(JsonObject schema)
    {
        if (schema["required"] is not JsonArray array) return [];

        var keys = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var key)) keys.Add(key);
        }

        return keys;
    }
}
