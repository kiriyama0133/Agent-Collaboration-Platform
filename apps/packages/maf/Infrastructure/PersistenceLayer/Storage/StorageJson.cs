using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maf.Infrastructure.PersistenceLayer.Storage;

/// <summary>
/// 行 JSON 的序列化选项：列名在 SQL 里起 camelCase 别名，反序列化时按名字直接对上；
/// 空值省略，取值口用 `?? null` 兜，省掉「没有这个键」与「键是 null」的区分。
/// </summary>
internal static class StorageJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
