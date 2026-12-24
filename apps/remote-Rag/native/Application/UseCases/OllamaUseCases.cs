using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Application.UseCases;

/// <summary>
/// Ollama 连接保活、模型管理、嵌入向量与切分策略用例。
/// </summary>
internal sealed class OllamaUseCases : IDisposable
{
    private readonly IRagSettingsStore _store;
    private readonly IOllamaGateway _gateway;
    private readonly object _statusLock = new();
    private readonly SemaphoreSlim _loopGate = new(1, 1);

    private OllamaConnectionStatus _status;
    private CancellationTokenSource? _loopCts;
    private bool _disposed;

    public OllamaUseCases(IRagSettingsStore store, IOllamaGateway gateway)
    {
        _store = store;
        _gateway = gateway;
        var initial = store.GetOllamaConfig();
        _status = OllamaSettings.MakeStatus(initial, initial.Enabled ? "disconnected" : "unconfigured");
        if (initial.Enabled) StartLoop();
    }

    public OllamaConfig GetConfig() => _store.GetOllamaConfig();

    public OllamaConfig SaveConfig(OllamaConfig incoming)
    {
        var saved = _store.SaveOllamaConfig(incoming);
        RestartLoop();
        return saved;
    }

    public OllamaConnectionStatus GetStatus()
    {
        lock (_statusLock) return _status;
    }

    public Task<OllamaConnectionStatus> TestAsync(OllamaConfig? overrideConfig)
    {
        var cfg = overrideConfig is null
            ? _store.GetOllamaConfig() with { Enabled = true }
            : OllamaSettings.Normalize(overrideConfig with { Enabled = true });

        return ProbeOnceAsync(cfg, CancellationToken.None);
    }

    public Task<IReadOnlyList<OllamaModelDto>> ListModelsAsync(string? baseUrlOverride, CancellationToken ct) =>
        _gateway.ListModelsAsync(ResolveBaseUrl(baseUrlOverride), ct);

    public Task<OllamaModelDetailDto> ShowModelAsync(string? baseUrlOverride, string model, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("缺少模型名称");
        return _gateway.ShowModelAsync(ResolveBaseUrl(baseUrlOverride), model.Trim(), ct);
    }

    public OllamaPullStateDto StartPull(string? baseUrlOverride, string model)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("缺少要安装的模型名称");
        return _gateway.StartPull(ResolveBaseUrl(baseUrlOverride), model.Trim());
    }

    public OllamaPullStateDto GetPullState() => _gateway.GetPullState();

    public OllamaPullStateDto CancelPull() => _gateway.CancelPull();

    public Task<OllamaEmbedResultDto> EmbedAsync(
        string? baseUrlOverride,
        string? modelOverride,
        string[] inputs,
        int? dimensionsOverride,
        CancellationToken ct)
    {
        if (inputs is not { Length: > 0 })
            throw new ArgumentException("缺少待向量化文本");

        var cfg = _store.GetOllamaConfig();
        var baseUrl = string.IsNullOrWhiteSpace(baseUrlOverride) ? cfg.BaseUrl : baseUrlOverride.Trim();
        var model = string.IsNullOrWhiteSpace(modelOverride) ? cfg.EmbeddingModel : modelOverride.Trim();
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("尚未选择嵌入模型");

        return _gateway.EmbedAsync(baseUrl, model, inputs, dimensionsOverride ?? cfg.EmbeddingDimensions, ct);
    }

    public ChunkingConfig GetChunkingConfig() => _store.GetChunkingConfig();

    public ChunkingConfig SaveChunkingConfig(ChunkingConfig incoming) => _store.SaveChunkingConfig(incoming);

    private string ResolveBaseUrl(string? baseUrlOverride) =>
        string.IsNullOrWhiteSpace(baseUrlOverride) ? _store.GetOllamaConfig().BaseUrl : baseUrlOverride.Trim();

    private void RestartLoop()
    {
        if (_disposed) return;
        StartLoop();
    }

    private void StartLoop()
    {
        var old = Interlocked.Exchange(ref _loopCts, new CancellationTokenSource());
        try { old?.Cancel(); } catch { }
        old?.Dispose();

        var token = _loopCts!.Token;
        var config = _store.GetOllamaConfig();
        _ = Task.Run(() => RunLoopAsync(config, token), token);
    }

    private async Task RunLoopAsync(OllamaConfig config, CancellationToken ct)
    {
        await _loopGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!config.Enabled)
            {
                SetStatus(OllamaSettings.MakeStatus(config, "unconfigured"));
                return;
            }

            var attempt = 0;
            while (!ct.IsCancellationRequested)
            {
                if (attempt == 0 && GetStatus().State != "connected")
                    SetStatus(OllamaSettings.MakeStatus(config, "connecting"));

                var probe = await ProbeOnceAsync(config, ct).ConfigureAwait(false);
                SetStatus(probe);

                if (probe.State == "connected")
                {
                    attempt = 0;
                    if (config.HeartbeatIntervalSeconds <= 0) return;
                    await Task.Delay(TimeSpan.FromSeconds(config.HeartbeatIntervalSeconds), ct).ConfigureAwait(false);
                }
                else
                {
                    attempt++;
                    var backoff = Math.Min(2 * Math.Pow(2, attempt - 1), 30);
                    await Task.Delay(TimeSpan.FromSeconds(backoff), ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _loopGate.Release();
        }
    }

    private async Task<OllamaConnectionStatus> ProbeOnceAsync(OllamaConfig config, CancellationToken ct)
    {
        try
        {
            var (version, latencyMs) = await _gateway.GetVersionAsync(config.BaseUrl, ct).ConfigureAwait(false);
            return OllamaSettings.MakeStatus(config, "connected", version: version, latencyMs: latencyMs);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return OllamaSettings.MakeStatus(config, "error", error: ex.Message);
        }
    }

    private void SetStatus(OllamaConnectionStatus status)
    {
        lock (_statusLock) _status = status;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var cts = Interlocked.Exchange(ref _loopCts, null);
        try { cts?.Cancel(); } catch { }
        cts?.Dispose();
        _loopGate.Dispose();
    }
}
