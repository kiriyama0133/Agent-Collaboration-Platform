using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Maf.Rag.Application;
using Maf.Rag.Contracts;
using Microsoft.JavaScript.NodeApi;

namespace Maf.Rag;

/// <summary>
/// N-API 导出入口：仅负责运行时初始化、请求反序列化与用例路由分发。
/// </summary>
[JSExport]
public static class MafRagModule
{
    private static readonly object Gate = new();
    private static RagRuntime? _runtime;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static string Init(string contextJson)
    {
        try
        {
            var env = Deserialize<HostContextEnvelope>(contextJson);
            var dataDir = env?.Context?.DataDir;
            if (string.IsNullOrWhiteSpace(dataDir))
                return Fail("invalid_input", "缺少数据目录 dataDir");

            lock (Gate)
            {
                if (_runtime is null)
                {
                    PreloadManagedAssemblies();
                    _runtime = RagRuntime.Create(dataDir);
                }

                return Ok(new { version = "1.0.0.0", database = _runtime.Store.DatabasePath });
            }
        }
        catch (Exception ex)
        {
            return Fail("init_failed", ex.Message);
        }
    }

    public static string Release(string contextJson) => Ok(new { released = true });

    public static async Task<string> Invoke(string method, string payloadJson)
    {
        var runtime = _runtime;
        if (runtime is null)
            return Fail("not_initialized", "Maf.Rag 尚未初始化，请先调用 Host.init");

        try
        {
            return method switch
            {
                // Database
                "Database.getConfig" => Ok(runtime.Database.GetConfig()),
                "Database.saveConfig" => SaveDbConfig(runtime, payloadJson),
                "Database.getStatus" => Ok(runtime.Database.GetStatus()),
                "Database.test" => Ok(await runtime.Database.TestAsync(Deserialize<DatabaseConfig>(payloadJson))),
                "Database.reconnect" => Ok(await runtime.Database.ReconnectAsync()),

                // Ollama & Chunking
                "Ollama.getConfig" => Ok(runtime.Ollama.GetConfig()),
                "Ollama.saveConfig" => SaveOllamaConfig(runtime, payloadJson),
                "Ollama.getStatus" => Ok(runtime.Ollama.GetStatus()),
                "Ollama.test" => Ok(await runtime.Ollama.TestAsync(Deserialize<OllamaConfig>(payloadJson))),
                "Ollama.listModels" => await ListModelsAsync(runtime, payloadJson),
                "Ollama.showModel" => await ShowModelAsync(runtime, payloadJson),
                "Ollama.pullStart" => StartPull(runtime, payloadJson),
                "Ollama.pullStatus" => Ok(runtime.Ollama.GetPullState()),
                "Ollama.pullCancel" => Ok(runtime.Ollama.CancelPull()),
                "Ollama.embed" => await EmbedAsync(runtime, payloadJson),
                "Ollama.getChunkingConfig" => Ok(runtime.Ollama.GetChunkingConfig()),
                "Ollama.saveChunkingConfig" => SaveChunkingConfig(runtime, payloadJson),

                // Documents & Indexing Queue
                "Document.list" => ListDocuments(runtime, payloadJson),
                "Document.listSources" => Ok(runtime.Documents.ListSources()),
                "Document.getStats" => Ok(runtime.Documents.GetStats()),
                "Document.getQueueStatus" => Ok(runtime.Documents.GetQueueStatus()),
                "Document.listChunks" => ListChunks(runtime, payloadJson),
                "Document.importFiles" => ImportFiles(runtime, payloadJson),
                "Document.importFolder" => ImportFolder(runtime, payloadJson),
                "Document.importText" => ImportText(runtime, payloadJson),
                "Document.scanSources" => Ok(runtime.Documents.ScanAllSources()),
                "Document.reindex" => ReindexDocuments(runtime, payloadJson),
                "Document.setEnabled" => await SetDocumentEnabledAsync(runtime, payloadJson),
                "Document.setEnabledBatch" => await SetDocumentsEnabledAsync(runtime, payloadJson),
                "Document.setPinned" => SetDocumentPinned(runtime, payloadJson),
                "Document.setChunkEnabled" => await SetChunkEnabledAsync(runtime, payloadJson),
                "Document.delete" => await DeleteDocumentsAsync(runtime, payloadJson),
                "Document.deleteSource" => DeleteSource(runtime, payloadJson),

                // Semantic Search
                "Search.query" => await SearchQueryAsync(runtime, payloadJson),

                _ => Fail("unknown_method", $"未知方法：{method}")
            };
        }
        catch (ArgumentException ex)
        {
            return Fail("invalid_input", ex.Message);
        }
        catch (Exception ex)
        {
            return Fail("internal_error", ex.Message);
        }
    }

    private static string SaveDbConfig(RagRuntime runtime, string payloadJson)
    {
        var incoming = Deserialize<DatabaseConfig>(payloadJson);
        return incoming is null
            ? Fail("invalid_input", "缺少数据库配置参数")
            : Ok(runtime.Database.SaveConfig(incoming));
    }

    private static string SaveOllamaConfig(RagRuntime runtime, string payloadJson)
    {
        var incoming = Deserialize<OllamaConfig>(payloadJson);
        return incoming is null
            ? Fail("invalid_input", "缺少 Ollama 配置参数")
            : Ok(runtime.Ollama.SaveConfig(incoming));
    }

    private static string SaveChunkingConfig(RagRuntime runtime, string payloadJson)
    {
        var incoming = Deserialize<ChunkingConfig>(payloadJson);
        return incoming is null
            ? Fail("invalid_input", "缺少切分配置参数")
            : Ok(runtime.Ollama.SaveChunkingConfig(incoming));
    }

    private static async Task<string> ListModelsAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<OllamaListRequest>(payloadJson);
        return Ok(await runtime.Ollama.ListModelsAsync(req?.BaseUrl, CancellationToken.None));
    }

    private static async Task<string> ShowModelAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<OllamaModelRequest>(payloadJson);
        if (req is null) return Fail("invalid_input", "缺少模型名称");
        return Ok(await runtime.Ollama.ShowModelAsync(req.BaseUrl, req.Model, CancellationToken.None));
    }

    private static string StartPull(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<OllamaModelRequest>(payloadJson);
        return req is null
            ? Fail("invalid_input", "缺少要安装的模型名称")
            : Ok(runtime.Ollama.StartPull(req.BaseUrl, req.Model));
    }

    private static async Task<string> EmbedAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<OllamaEmbedRequest>(payloadJson);
        if (req is null) return Fail("invalid_input", "缺少待向量化文本");
        return Ok(await runtime.Ollama.EmbedAsync(
            req.BaseUrl, req.Model, req.Input, req.Dimensions, CancellationToken.None));
    }

    private static string ListDocuments(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ListDocumentsRequest>(payloadJson);
        return Ok(runtime.Documents.ListDocuments(req?.Status, req?.Query, req?.Page ?? 1, req?.PageSize ?? 20));
    }

    private static string ListChunks(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<DocumentIdRequest>(payloadJson);
        return req is null || string.IsNullOrWhiteSpace(req.Id)
            ? Fail("invalid_input", "缺少文档 ID")
            : Ok(runtime.Documents.ListChunks(req.Id));
    }

    private static string ImportFiles(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ImportFilesRequest>(payloadJson);
        return req is null
            ? Fail("invalid_input", "缺少文件路径列表")
            : Ok(runtime.Documents.ImportFiles(req.Paths, req.Strategy));
    }

    private static string ImportFolder(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ImportFolderRequest>(payloadJson);
        return req is null
            ? Fail("invalid_input", "缺少目录路径")
            : Ok(runtime.Documents.ImportFolder(req.Path, req.WatchEnabled, req.Strategy));
    }

    private static string ImportText(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ImportTextRequest>(payloadJson);
        return req is null
            ? Fail("invalid_input", "缺少文本内容")
            : Ok(runtime.Documents.ImportText(req.Title, req.Content, req.SourceLabel, req.Strategy));
    }

    private static string ReindexDocuments(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<DocumentIdsRequest>(payloadJson);
        if (req is not null) runtime.Documents.ReindexDocuments(req.Ids);
        return Ok(new { queued = req?.Ids?.Length ?? 0 });
    }

    private static async Task<string> SetDocumentEnabledAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ToggleDocumentRequest>(payloadJson);
        if (req is null || string.IsNullOrWhiteSpace(req.Id))
            return Fail("invalid_input", "缺少文档 ID");
        return Ok(new { updated = await runtime.Documents.SetDocumentEnabledAsync(req.Id, req.Enabled, CancellationToken.None) });
    }

    private static async Task<string> SetDocumentsEnabledAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ToggleDocumentsBatchRequest>(payloadJson);
        if (req is null || req.Ids is not { Length: > 0 })
            return Fail("invalid_input", "缺少文档 ID 列表");
        return Ok(new { updated = await runtime.Documents.SetDocumentsEnabledAsync(req.Ids, req.Enabled, CancellationToken.None) });
    }

    private static string SetDocumentPinned(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<PinDocumentRequest>(payloadJson);
        if (req is null || string.IsNullOrWhiteSpace(req.Id))
            return Fail("invalid_input", "缺少文档 ID");
        return Ok(new { updated = runtime.Documents.SetDocumentPinned(req.Id, req.Pinned) });
    }

    private static async Task<string> SetChunkEnabledAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<ToggleChunkRequest>(payloadJson);
        if (req is null || string.IsNullOrWhiteSpace(req.ChunkId))
            return Fail("invalid_input", "缺少分段 ID");
        return Ok(new { updated = await runtime.Documents.SetChunkEnabledAsync(req.ChunkId, req.Enabled, CancellationToken.None) });
    }

    private static async Task<string> DeleteDocumentsAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<DocumentIdsRequest>(payloadJson);
        if (req is not null)
            await runtime.Documents.DeleteDocumentsAsync(req.Ids, CancellationToken.None);
        return Ok(new { deleted = req?.Ids?.Length ?? 0 });
    }

    private static string DeleteSource(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<DocumentIdRequest>(payloadJson);
        if (req is null || string.IsNullOrWhiteSpace(req.Id))
            return Fail("invalid_input", "缺少目录 ID");
        runtime.Documents.DeleteSource(req.Id);
        return Ok(new { deleted = true });
    }

    private static async Task<string> SearchQueryAsync(RagRuntime runtime, string payloadJson)
    {
        var req = Deserialize<RagSearchRequest>(payloadJson);
        if (req is null) return Fail("invalid_input", "缺少检索参数");
        return Ok(await runtime.Search.QueryAsync(
            req.Query, req.TopK, req.MinScore, req.DocumentIds, CancellationToken.None));
    }

    private static void PreloadManagedAssemblies()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var directory = Path.GetDirectoryName(assembly.Location);
        if (string.IsNullOrEmpty(directory)) return;

        var alc = AssemblyLoadContext.GetLoadContext(assembly) ?? AssemblyLoadContext.Default;
        var loadedNames = alc.Assemblies
            .Select(a => a.GetName().Name)
            .Where(n => !string.IsNullOrEmpty(n))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(directory, "*.dll"))
        {
            var simpleName = Path.GetFileNameWithoutExtension(path);
            if (loadedNames.Contains(simpleName)) continue;
            if (simpleName.StartsWith("Microsoft.JavaScript.NodeApi", StringComparison.OrdinalIgnoreCase)) continue;

            try
            {
                alc.LoadFromAssemblyPath(path);
                loadedNames.Add(simpleName);
            }
            catch (BadImageFormatException) { }
            catch (FileLoadException) { }
        }
    }

    private static T? Deserialize<T>(string json) =>
        string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, JsonOptions);

    private static string Ok<T>(T value) =>
        JsonSerializer.Serialize(new { ok = true, value }, JsonOptions);

    private static string Fail(string code, string message) =>
        JsonSerializer.Serialize(new { ok = false, error = new { code, message } }, JsonOptions);
}
