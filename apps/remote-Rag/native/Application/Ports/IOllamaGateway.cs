using Maf.Rag.Contracts;

namespace Maf.Rag.Application.Ports;

internal interface IOllamaGateway : IDisposable
{
    Task<(string Version, long LatencyMs)> GetVersionAsync(string baseUrl, CancellationToken ct);
    Task<IReadOnlyList<OllamaModelDto>> ListModelsAsync(string baseUrl, CancellationToken ct);
    Task<OllamaModelDetailDto> ShowModelAsync(string baseUrl, string model, CancellationToken ct);
    OllamaPullStateDto GetPullState();
    OllamaPullStateDto StartPull(string baseUrl, string model);
    OllamaPullStateDto CancelPull();
    Task<OllamaEmbedResultDto> EmbedAsync(
        string baseUrl,
        string model,
        string[] inputs,
        int? dimensions,
        CancellationToken ct);
}
