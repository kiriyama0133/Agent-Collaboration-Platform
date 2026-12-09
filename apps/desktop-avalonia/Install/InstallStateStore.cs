using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Kiriyama.AgentDesktop.Install;

/// <summary>
/// 安装账本的读写。
///
/// 两件事必须成立，否则会丢数据：
/// 1. **原子写**——先写 <c>.tmp</c> 再替换，进程被 kill 时不会留下半截 JSON；
/// 2. **串行化**——安装、卸载、切换版本都会读改写同一份文件，靠一把锁把并发挡在门外。
///    锁的粒度是「整本账」，因为一次安装本来就要改多个字段，拆细了反而更容易写坏。
/// </summary>
public sealed class InstallStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null, // 显式 [JsonPropertyName] 已经定好了形状，别再叠一层转换
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<T> ReadAsync<T>(string file, CancellationToken ct = default)
        where T : class, new()
    {
        if (!File.Exists(file)) return new T();

        try
        {
            await using var stream = File.OpenRead(file);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, ct).ConfigureAwait(false)
                ?? new T();
        }
        catch (JsonException)
        {
            // 账本坏了不该挡住启动。代价是「忘记装过什么」——文件还在磁盘上，
            // 用户重装一次就能恢复，而启动失败是死路。
            return new T();
        }
    }

    public async Task UpdateAsync<T>(string file, Func<T, T> mutate, CancellationToken ct = default)
        where T : class, new()
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var document = await ReadAsync<T>(file, ct).ConfigureAwait(false);
            var next = mutate(document);

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);

            var temp = file + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, next, JsonOptions, ct).ConfigureAwait(false);
            }

            File.Move(temp, file, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }
}
