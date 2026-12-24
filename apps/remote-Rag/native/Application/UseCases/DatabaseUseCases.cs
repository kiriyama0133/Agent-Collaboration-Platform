using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Application.UseCases;

/// <summary>
/// 向量数据库配置与心跳守护用例：通过 IVectorDatabaseAdapterRegistry 按引擎动态路由适配器。
/// </summary>
internal sealed class DatabaseUseCases : IDisposable
{
    private readonly IRagSettingsStore _store;
    private readonly IVectorDatabaseAdapterRegistry _adapters;
    private readonly object _statusLock = new();
    private readonly SemaphoreSlim _loopGate = new(1, 1);

    private DatabaseConnectionStatus _status;
    private CancellationTokenSource? _loopCts;
    private bool _disposed;

    public DatabaseUseCases(IRagSettingsStore store, IVectorDatabaseAdapterRegistry adapters)
    {
        _store = store;
        _adapters = adapters;
        var initial = store.GetDatabaseSecretConfig();
        _status = DatabaseSettings.MakeStatus(initial, initial.Enabled ? "disconnected" : "unconfigured");
        if (initial.Enabled) StartLoop();
    }

    public DatabaseConfig GetConfig() => _store.GetDatabaseRedactedConfig();

    public DatabaseConfig SaveConfig(DatabaseConfig incoming)
    {
        var saved = _store.SaveDatabaseConfig(incoming);
        RestartLoop();
        return saved;
    }

    public DatabaseConnectionStatus GetStatus()
    {
        lock (_statusLock) return _status;
    }

    public async Task<DatabaseConnectionStatus> ReconnectAsync()
    {
        if (_disposed) return GetStatus();
        RestartLoop();
        await Task.Delay(50).ConfigureAwait(false);
        return GetStatus();
    }

    public Task<DatabaseConnectionStatus> TestAsync(DatabaseConfig? overrideConfig)
    {
        var existing = _store.GetDatabaseSecretConfig();
        var merged = overrideConfig is null
            ? existing with { Enabled = true }
            : DatabaseSettings.MergeWithExisting(overrideConfig with { Enabled = true }, existing);

        return _adapters.Resolve(merged.Engine).ProbeOnceAsync(merged, CancellationToken.None);
    }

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
        var config = _store.GetDatabaseSecretConfig();
        _ = Task.Run(() => RunMonitorLoopAsync(config, token), token);
    }

    private async Task RunMonitorLoopAsync(DatabaseConfig config, CancellationToken ct)
    {
        await _loopGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!config.Enabled)
            {
                SetStatus(DatabaseSettings.MakeStatus(config, "unconfigured"));
                return;
            }

            var adapter = _adapters.Resolve(config.Engine);
            var attempt = 0;
            while (!ct.IsCancellationRequested)
            {
                SetStatus(DatabaseSettings.MakeStatus(config, "connecting"));

                if (adapter.SupportsPersistentSession)
                {
                    var ok = await RunPersistentSessionAsync(adapter, config, ct).ConfigureAwait(false);
                    if (ok) attempt = 0;
                }
                else
                {
                    var probe = await adapter.ProbeOnceAsync(config, ct).ConfigureAwait(false);
                    SetStatus(probe);
                    if (probe.State == "connected")
                    {
                        attempt = 0;
                        if (config.HeartbeatIntervalSeconds <= 0) return;
                        await Task.Delay(TimeSpan.FromSeconds(config.HeartbeatIntervalSeconds), ct).ConfigureAwait(false);
                        continue;
                    }
                }

                if (ct.IsCancellationRequested) break;
                attempt++;
                var backoffSec = Math.Min(2 * Math.Pow(2, attempt - 1), 30);
                await Task.Delay(TimeSpan.FromSeconds(backoffSec), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _loopGate.Release();
        }
    }

    private async Task<bool> RunPersistentSessionAsync(
        IVectorDatabaseAdapter adapter,
        DatabaseConfig config,
        CancellationToken ct)
    {
        IDatabaseSession? session = null;
        try
        {
            session = await adapter.OpenPersistentSessionAsync(config, ct).ConfigureAwait(false);
            SetStatus(session.InitialStatus);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetStatus(DatabaseSettings.MakeStatus(config, "error", error: ex.Message));
            return false;
        }

        await using (session)
        {
            if (config.HeartbeatIntervalSeconds <= 0)
            {
                await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                return true;
            }

            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(config.HeartbeatIntervalSeconds), ct).ConfigureAwait(false);
                try
                {
                    var latencyMs = await session.PingAsync(ct).ConfigureAwait(false);
                    var prev = GetStatus();
                    SetStatus(prev with
                    {
                        State = "connected",
                        LatencyMs = latencyMs,
                        CheckedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    });
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    SetStatus(DatabaseSettings.MakeStatus(config, "error", error: $"心跳检测失败：{ex.Message}"));
                    return true;
                }
            }
        }

        return true;
    }

    private void SetStatus(DatabaseConnectionStatus status)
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
