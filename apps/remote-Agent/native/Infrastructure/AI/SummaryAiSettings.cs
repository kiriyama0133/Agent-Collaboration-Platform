using System.Text.Json;
using Maf.Agent.Application;
using Maf.Agent.Domain;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 独立摘要模型配置持久化实现（存储于 <c>runtime_settings["summary_ai"]</c>）。
/// 遵循凭据隔离原则：API Key 仅保留在后端 SQLite，绝不通过前端快照回传明文。
/// </summary>
public sealed class SummaryAiSettings : ISummaryAiSettings
{
    private const string SettingKey = "summary_ai";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ISessionStore? _store;
    private readonly Lock _lock = new();
    private SummaryAiConfig _current = new(SummaryModelModes.FollowPrimary, string.Empty, string.Empty, string.Empty);

    public SummaryAiSettings(ISessionStore? store = null)
    {
        _store = store;
        var raw = store?.ReadSetting(SettingKey);
        if (string.IsNullOrWhiteSpace(raw)) return;

        try
        {
            var dto = JsonSerializer.Deserialize<PersistedSummaryAiDto>(raw, JsonOptions);
            if (dto is null) return;

            var mode = SummaryModelModes.Normalize(dto.Mode);
            var timeout = dto.TimeoutSeconds is > 0 ? TimeSpan.FromSeconds(dto.TimeoutSeconds.Value) : (TimeSpan?)null;
            _current = new SummaryAiConfig(
                mode,
                dto.Endpoint ?? string.Empty,
                dto.ApiKey ?? string.Empty,
                dto.ModelId ?? string.Empty,
                timeout);
        }
        catch (JsonException)
        {
        }
    }

    public SummaryAiConfig Current
    {
        get
        {
            lock (_lock) return _current;
        }
    }

    public SummaryAiConfig Update(
        string? mode,
        string? endpoint,
        string? apiKey,
        string? modelId,
        TimeSpan? timeout)
    {
        var normalizedMode = SummaryModelModes.Normalize(mode);
        if (timeout is { TotalSeconds: <= 0 or > 600 })
        {
            throw new InputValidationException("摘要模型请求超时需在 1 到 600 秒之间");
        }

        lock (_lock)
        {
            if (normalizedMode == SummaryModelModes.FollowPrimary)
            {
                _current = _current with { Mode = SummaryModelModes.FollowPrimary };
                Persist(_current);
                return _current;
            }

            var cleanEndpoint = AiSettings.ValidateHttpUrl(endpoint, "摘要模型 Base URL");
            if (string.IsNullOrWhiteSpace(modelId))
            {
                throw new InputValidationException("自定义摘要模型 ID 不能为空");
            }

            var incomingKey = apiKey?.Trim() ?? string.Empty;
            var sameEndpoint = string.Equals(_current.Endpoint, cleanEndpoint, StringComparison.OrdinalIgnoreCase);
            var resolvedKey = incomingKey.Length > 0
                ? incomingKey
                : (sameEndpoint ? _current.ApiKey : string.Empty);

            if (string.IsNullOrWhiteSpace(resolvedKey))
            {
                throw !sameEndpoint && !string.IsNullOrWhiteSpace(_current.ApiKey)
                    ? new InputValidationException("修改摘要模型 Base URL 时必须重新填写 API Key")
                    : new InputValidationException("自定义摘要模型尚未配置 API Key");
            }

            _current = new SummaryAiConfig(
                SummaryModelModes.Custom,
                cleanEndpoint,
                resolvedKey,
                modelId.Trim(),
                timeout);
            Persist(_current);
            return _current;
        }
    }

    private void Persist(SummaryAiConfig cfg)
    {
        _store?.WriteSetting(
            SettingKey,
            JsonSerializer.Serialize(
                new PersistedSummaryAiDto(cfg.Mode, cfg.Endpoint, cfg.ApiKey, cfg.ModelId, cfg.NetworkTimeout?.TotalSeconds),
                JsonOptions));
    }

    private sealed record PersistedSummaryAiDto(
        string Mode,
        string? Endpoint,
        string? ApiKey,
        string? ModelId,
        double? TimeoutSeconds);
}
