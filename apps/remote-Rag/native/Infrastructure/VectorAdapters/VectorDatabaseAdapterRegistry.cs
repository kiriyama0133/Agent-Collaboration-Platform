using Maf.Rag.Application.Ports;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.VectorAdapters;

internal sealed class VectorDatabaseAdapterRegistry : IVectorDatabaseAdapterRegistry, IDisposable
{
    private readonly Dictionary<string, IVectorDatabaseAdapter> _adapters;

    public VectorDatabaseAdapterRegistry(IEnumerable<IVectorDatabaseAdapter> adapters)
    {
        _adapters = adapters.ToDictionary(a => a.Engine, StringComparer.OrdinalIgnoreCase);
    }

    public IVectorDatabaseAdapter Resolve(string engine)
    {
        var key = DatabaseSettings.NormalizeEngine(engine);
        if (_adapters.TryGetValue(key, out var adapter))
            return adapter;
        throw new NotSupportedException($"不支持的向量数据库引擎：{engine}");
    }

    public void Dispose()
    {
        foreach (var adapter in _adapters.Values)
        {
            if (adapter is IDisposable d) d.Dispose();
        }
    }
}
