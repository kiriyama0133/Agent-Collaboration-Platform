using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Maf.Rag.Application.Ports;
using Maf.Rag.Contracts;
using Maf.Rag.Domain;

namespace Maf.Rag.Infrastructure.Ollama;

internal sealed class HttpOllamaGateway : IOllamaGateway
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly HttpClient _embedHttp = new() { Timeout = TimeSpan.FromMinutes(3) };
    private readonly HttpClient _pullHttp = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly object _pullLock = new();

    private CancellationTokenSource? _pullCts;
    private OllamaPullStateDto _pullState = IdlePullState();

    public async Task<(string Version, long LatencyMs)> GetVersionAsync(string baseUrl, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var resp = await _http.GetAsync($"{OllamaSettings.CleanBaseUrl(baseUrl)}/api/version", ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(
            await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            cancellationToken: ct).ConfigureAwait(false);
        var ver = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() ?? "unknown" : "unknown";
        return (ver, sw.ElapsedMilliseconds);
    }

    public async Task<IReadOnlyList<OllamaModelDto>> ListModelsAsync(string baseUrl, CancellationToken ct)
    {
        using var resp = await _http.GetAsync($"{OllamaSettings.CleanBaseUrl(baseUrl)}/api/tags", ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(
            await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            cancellationToken: ct).ConfigureAwait(false);

        var result = new List<OllamaModelDto>();
        if (!doc.RootElement.TryGetProperty("models", out var modelsEl) || modelsEl.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in modelsEl.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrEmpty(name)) continue;

            var size = item.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : 0;
            var modifiedAt = item.TryGetProperty("modified_at", out var m) ? m.GetString() : null;

            string? family = null;
            string? paramSize = null;
            string? quant = null;
            if (item.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Object)
            {
                family = d.TryGetProperty("family", out var f) ? f.GetString() : null;
                paramSize = d.TryGetProperty("parameter_size", out var p) ? p.GetString() : null;
                quant = d.TryGetProperty("quantization_level", out var q) ? q.GetString() : null;
            }

            result.Add(new OllamaModelDto(
                name,
                size,
                family,
                paramSize,
                quant,
                modifiedAt,
                OllamaSettings.IsLikelyEmbeddingModel(name, family),
                null));
        }

        return result;
    }

    public async Task<OllamaModelDetailDto> ShowModelAsync(string baseUrl, string model, CancellationToken ct)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new { model }, JsonOptions),
            Encoding.UTF8,
            "application/json");
        using var resp = await _http.PostAsync($"{OllamaSettings.CleanBaseUrl(baseUrl)}/api/show", content, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(
            await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            cancellationToken: ct).ConfigureAwait(false);

        var caps = new List<string>();
        if (doc.RootElement.TryGetProperty("capabilities", out var capsEl) && capsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in capsEl.EnumerateArray())
            {
                if (c.GetString() is { Length: > 0 } s) caps.Add(s);
            }
        }

        int? embeddingLength = null;
        int? contextLength = null;
        if (doc.RootElement.TryGetProperty("model_info", out var infoEl) && infoEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in infoEl.EnumerateObject())
            {
                if (embeddingLength is null
                    && prop.Name.EndsWith(".embedding_length", StringComparison.OrdinalIgnoreCase)
                    && prop.Value.TryGetInt32(out var dim))
                {
                    embeddingLength = dim;
                }
                else if (contextLength is null
                    && prop.Name.EndsWith(".context_length", StringComparison.OrdinalIgnoreCase)
                    && prop.Value.TryGetInt32(out var ctx))
                {
                    contextLength = ctx;
                }
            }
        }

        string? family = null;
        string? paramSize = null;
        if (doc.RootElement.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Object)
        {
            family = d.TryGetProperty("family", out var f) ? f.GetString() : null;
            paramSize = d.TryGetProperty("parameter_size", out var p) ? p.GetString() : null;
        }

        return new OllamaModelDetailDto(model, [.. caps], embeddingLength, contextLength, family, paramSize);
    }

    public OllamaPullStateDto GetPullState()
    {
        lock (_pullLock) return _pullState;
    }

    public OllamaPullStateDto StartPull(string baseUrl, string model)
    {
        var cleanModel = model.Trim();
        if (string.IsNullOrEmpty(cleanModel))
            throw new ArgumentException("模型名称不能为空");

        CancellationToken token;
        lock (_pullLock)
        {
            if (_pullState.Running)
                throw new InvalidOperationException($"正在拉取模型 {_pullState.Model}，请等待完成或先取消");

            _pullCts?.Dispose();
            _pullCts = new CancellationTokenSource();
            token = _pullCts.Token;
            _pullState = new OllamaPullStateDto(
                Running: true,
                Model: cleanModel,
                Status: "正在连接 Ollama 仓库…",
                Completed: 0,
                Total: 0,
                Percent: 0,
                Error: null,
                UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        _ = Task.Run(() => RunPullLoopAsync(OllamaSettings.CleanBaseUrl(baseUrl), cleanModel, token), CancellationToken.None);
        return GetPullState();
    }

    public OllamaPullStateDto CancelPull()
    {
        lock (_pullLock)
        {
            try { _pullCts?.Cancel(); } catch { }
            if (_pullState.Running)
            {
                _pullState = _pullState with
                {
                    Running = false,
                    Status = "已取消拉取",
                    Error = null,
                    UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                };
            }
            return _pullState;
        }
    }

    public async Task<OllamaEmbedResultDto> EmbedAsync(
        string baseUrl,
        string model,
        string[] inputs,
        int? dimensions,
        CancellationToken ct)
    {
        var payload = dimensions is > 0
            ? (object)new { model, input = inputs, dimensions }
            : new { model, input = inputs };

        using var resp = await _embedHttp
            .PostAsJsonAsync($"{OllamaSettings.CleanBaseUrl(baseUrl)}/api/embed", payload, JsonOptions, ct)
            .ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(
            await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            cancellationToken: ct).ConfigureAwait(false);

        var vectors = new List<float[]>();
        if (doc.RootElement.TryGetProperty("embeddings", out var embs) && embs.ValueKind == JsonValueKind.Array)
        {
            foreach (var vec in embs.EnumerateArray())
            {
                var arr = new List<float>();
                foreach (var num in vec.EnumerateArray()) arr.Add(num.GetSingle());
                vectors.Add([.. arr]);
            }
        }

        var dims = vectors.Count > 0 ? vectors[0].Length : (dimensions ?? 0);
        return new OllamaEmbedResultDto(model, dims, [.. vectors]);
    }

    private async Task RunPullLoopAsync(string baseUrl, string model, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/pull")
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { model, stream = true }, JsonOptions),
                    Encoding.UTF8,
                    "application/json")
            };

            using var resp = await _pullHttp
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line is null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;

                if (root.TryGetProperty("error", out var errEl) && errEl.GetString() is { Length: > 0 } errMsg)
                {
                    SetPullState(new OllamaPullStateDto(
                        false, model, "拉取失败", 0, 0, 0, errMsg, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                    return;
                }

                var statusText = root.TryGetProperty("status", out var st) ? st.GetString() ?? "downloading" : "downloading";
                var completed = root.TryGetProperty("completed", out var c) && c.TryGetInt64(out var cv) ? cv : 0;
                var total = root.TryGetProperty("total", out var t) && t.TryGetInt64(out var tv) ? tv : 0;
                var pct = total > 0 ? (int)Math.Clamp(completed * 100L / total, 0, 100) : (statusText == "success" ? 100 : 0);

                SetPullState(new OllamaPullStateDto(
                    Running: statusText != "success",
                    Model: model,
                    Status: statusText == "success" ? "安装完成" : statusText,
                    Completed: completed,
                    Total: total,
                    Percent: pct,
                    Error: null,
                    UpdatedAt: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            }

            var final = GetPullState();
            if (final.Running)
            {
                SetPullState(final with
                {
                    Running = false,
                    Status = "安装完成",
                    Percent = 100,
                    UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
            }
        }
        catch (OperationCanceledException)
        {
            SetPullState(new OllamaPullStateDto(
                false, model, "已取消拉取", 0, 0, 0, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        }
        catch (Exception ex)
        {
            SetPullState(new OllamaPullStateDto(
                false, model, "拉取失败", 0, 0, 0, ex.Message, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        }
    }

    private void SetPullState(OllamaPullStateDto next)
    {
        lock (_pullLock) _pullState = next;
    }

    private static OllamaPullStateDto IdlePullState() =>
        new(false, null, "idle", 0, 0, 0, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public void Dispose()
    {
        try { _pullCts?.Cancel(); } catch { }
        _pullCts?.Dispose();
        _http.Dispose();
        _embedHttp.Dispose();
        _pullHttp.Dispose();
    }
}
