using MafService.Application.Services;
using MafService.Contracts.OpenAI;
using Microsoft.Extensions.Configuration;

namespace MafService.Infrastructure.OpenAI;

// 单例配置持有者。构造阶段只读配置、不建任何 HTTP 客户端——
// 启动时 ApiKey 通常还是空的，客户端的可用性由发消息那一刻决定。
public sealed class AiProviderSettings : IAiProviderSettings
{
    private readonly Lock _lock = new();
    private CustomOpenAIConfig _current;

    public AiProviderSettings(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        _current = new CustomOpenAIConfig
        {
            Endpoint = configuration["OpenAI:Endpoint"] ?? string.Empty,
            ApiKey = configuration["OpenAI:ApiKey"] ?? string.Empty,
            ModelId = configuration["OpenAI:ModelId"] ?? string.Empty
        };
    }

    public CustomOpenAIConfig Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    public void Update(CustomOpenAIConfig config)
    {
        // 保存时就拦住：配错了不应该等到用户发第一条消息才知道
        AiProviderConfigGuard.EnsureUsable(config);

        lock (_lock)
        {
            _current = config;
        }
    }
}
