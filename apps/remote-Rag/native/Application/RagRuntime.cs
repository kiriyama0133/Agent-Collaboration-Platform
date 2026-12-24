using Maf.Rag.Application.Ports;
using Maf.Rag.Application.UseCases;
using Maf.Rag.Infrastructure.Ollama;
using Maf.Rag.Infrastructure.Parsers;
using Maf.Rag.Infrastructure.Persistence;
using Maf.Rag.Infrastructure.VectorAdapters;

namespace Maf.Rag.Application;

/// <summary>
/// 组合根（Composition Root）：装配向量数据库适配器注册表、持久化存储与各领域用例。
/// </summary>
internal sealed class RagRuntime : IDisposable
{
    private readonly IOllamaGateway _ollamaGateway;
    private readonly VectorDatabaseAdapterRegistry _adapterRegistry;

    public IRagSettingsStore Store { get; }
    public DatabaseUseCases Database { get; }
    public OllamaUseCases Ollama { get; }
    public DocumentUseCases Documents { get; }
    public SearchUseCases Search { get; }

    private RagRuntime(
        IRagSettingsStore store,
        IOllamaGateway ollamaGateway,
        VectorDatabaseAdapterRegistry adapterRegistry,
        DatabaseUseCases database,
        OllamaUseCases ollama,
        DocumentUseCases documents,
        SearchUseCases search)
    {
        Store = store;
        _ollamaGateway = ollamaGateway;
        _adapterRegistry = adapterRegistry;
        Database = database;
        Ollama = ollama;
        Documents = documents;
        Search = search;
    }

    public static RagRuntime Create(string dataDir)
    {
        var store = new SqliteRagSettingsStore();
        store.Initialize(dataDir);

        var docStore = new SqliteDocumentStore();
        docStore.Initialize(store.DatabasePath);

        var ollamaGateway = new HttpOllamaGateway();
        var adapterRegistry = new VectorDatabaseAdapterRegistry([
            new PgVectorAdapter(),
            new QdrantVectorAdapter(),
            new HttpVectorDatabaseAdapter("milvus", "Milvus", "/healthz"),
            new HttpVectorDatabaseAdapter("chroma", "Chroma", "/api/v2/heartbeat"),
            new HttpVectorDatabaseAdapter("weaviate", "Weaviate", "/v1/.well-known/ready"),
            new SqliteVecAdapter()
        ]);
        IReadOnlyList<IDocumentParser> parsers = [new MarkdownDocumentParser(), new PlainTextDocumentParser()];

        var dbUseCases = new DatabaseUseCases(store, adapterRegistry);
        var ollamaUseCases = new OllamaUseCases(store, ollamaGateway);
        var docUseCases = new DocumentUseCases(store, docStore, adapterRegistry, ollamaGateway, parsers);
        var searchUseCases = new SearchUseCases(store, docStore, adapterRegistry, ollamaGateway);

        return new RagRuntime(store, ollamaGateway, adapterRegistry, dbUseCases, ollamaUseCases, docUseCases, searchUseCases);
    }

    public void Dispose()
    {
        Documents.Dispose();
        Database.Dispose();
        Ollama.Dispose();
        _adapterRegistry.Dispose();
        _ollamaGateway.Dispose();
    }
}
