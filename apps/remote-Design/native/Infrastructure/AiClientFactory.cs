using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json;
using Maf.Design.Application;
using Maf.Design.Domain;
using Microsoft.Extensions.AI;
using OpenAI;

namespace Maf.Design.Infrastructure;

public sealed class AiSettings : IAiSettings
{
    private const string SettingKey = "ai";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ISessionStore? _store;
    private readonly Lock _lock = new();
    private AiConfig _current = new(string.Empty, string.Empty, string.Empty);

    public AiSettings(ISessionStore? store = null)
    {
        _store = store;
        var raw = store?.ReadSetting(SettingKey);
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var dto = JsonSerializer.Deserialize<PersistedAiDto>(raw, JsonOptions);
                if (dto is not null && !string.IsNullOrWhiteSpace(dto.Endpoint) && !string.IsNullOrWhiteSpace(dto.ModelId))
                {
                    var timeout = dto.TimeoutSeconds is > 0 ? TimeSpan.FromSeconds(dto.TimeoutSeconds.Value) : (TimeSpan?)null;
                    _current = new AiConfig(dto.Endpoint, dto.ApiKey ?? string.Empty, dto.ModelId, timeout);
                }
            }
            catch (JsonException)
            {
            }
        }
    }

    public AiConfig Current
    {
        get
        {
            lock (_lock) return _current;
        }
    }

    public AiConfig Update(string? endpoint, string? apiKey, string? modelId, TimeSpan? timeout)
    {
        var cleanEndpoint = ValidateHttpUrl(endpoint, "Base URL");
        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new InputValidationException("模型 ID 不能为空");
        }
        if (timeout is { TotalSeconds: <= 0 or > 600 })
        {
            throw new InputValidationException("模型请求超时需在 1 到 600 秒之间");
        }

        var incomingKey = apiKey?.Trim() ?? string.Empty;

        lock (_lock)
        {
            var sameEndpoint = string.Equals(_current.Endpoint, cleanEndpoint, StringComparison.OrdinalIgnoreCase);
            var resolvedKey = incomingKey.Length > 0
                ? incomingKey
                : (sameEndpoint ? _current.ApiKey : string.Empty);

            if (string.IsNullOrWhiteSpace(resolvedKey))
            {
                throw !sameEndpoint && !string.IsNullOrWhiteSpace(_current.ApiKey)
                    ? new InputValidationException("修改 Base URL 时必须重新填写 API Key")
                    : new AiProviderNotConfiguredException("尚未配置 API Key，请在设置 → OpenPencil 模型提供商中填写后再试");
            }

            _current = new AiConfig(cleanEndpoint, resolvedKey, modelId.Trim(), timeout);
            _store?.WriteSetting(
                SettingKey,
                JsonSerializer.Serialize(new PersistedAiDto(_current.Endpoint, _current.ApiKey, _current.ModelId, _current.NetworkTimeout?.TotalSeconds), JsonOptions));
            return _current;
        }
    }

    internal static string ValidateHttpUrl(string? raw, string label)
    {
        var trimmed = raw?.Trim() ?? string.Empty;
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InputValidationException($"{label} 必须是合法的 http/https 地址");
        }

        return trimmed.TrimEnd('/');
    }

    private sealed record PersistedAiDto(string Endpoint, string? ApiKey, string ModelId, double? TimeoutSeconds);
}

public sealed class AiClientProvider : IAiClientProvider
{
    private static readonly ProviderAdapter Fallback = new("openai-compatible", RequiresReasoningEcho: false, InputTokenBudget: null, MaxOutputTokens: null);

    private static readonly HttpClient SharedHttp = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public IChatClient CreateClient(AiConfig config)
    {
        AiSettings.ValidateHttpUrl(config.Endpoint, "Base URL");
        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new AiProviderNotConfiguredException("尚未配置 API Key，请在设置 → OpenPencil 模型提供商中填写后再试");
        }
        if (string.IsNullOrWhiteSpace(config.ModelId))
        {
            throw new InputValidationException("模型 ID 不能为空");
        }

        var options = new OpenAIClientOptions
        {
            Endpoint = new Uri(config.Endpoint),
            Transport = new HttpClientPipelineTransport(SharedHttp)
        };

        if (config.NetworkTimeout.HasValue)
        {
            options.NetworkTimeout = config.NetworkTimeout.Value;
        }

        return new OpenAIClient(new ApiKeyCredential(config.ApiKey), options)
            .GetChatClient(config.ModelId)
            .AsIChatClient();
    }

    public ProviderAdapter ResolveAdapter(string? endpoint, string? modelId)
    {
        var model = (modelId ?? string.Empty).Trim();
        var host = Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;

        if (host.Contains("anthropic", StringComparison.OrdinalIgnoreCase) || model.StartsWith("claude", StringComparison.OrdinalIgnoreCase))
        {
            return new ProviderAdapter("claude", RequiresReasoningEcho: true, InputTokenBudget: null, MaxOutputTokens: null);
        }
        if (host.Contains("googleapis", StringComparison.OrdinalIgnoreCase) || model.StartsWith("gemini", StringComparison.OrdinalIgnoreCase))
        {
            return new ProviderAdapter("gemini", RequiresReasoningEcho: true, InputTokenBudget: null, MaxOutputTokens: null);
        }
        if (model.StartsWith("o1", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("o3", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("o4", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase))
        {
            return new ProviderAdapter("openai-reasoning", RequiresReasoningEcho: true, InputTokenBudget: null, MaxOutputTokens: null);
        }

        return Fallback;
    }
}
