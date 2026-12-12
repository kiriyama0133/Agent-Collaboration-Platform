using Maf.Application.Services;
using Maf.Contracts.OpenAI;

namespace Maf.Infrastructure.OpenAI;

// 单例配置持有者。构造阶段不建任何 HTTP 客户端——
// ApiKey 由 Node 侧在启动时通过 N-API 灌进来（桌面端自己的设置库里存着），模块内不落盘。
public sealed class AiProviderSettings : IAiProviderSettings
{
    private readonly Lock _lock = new();
    private CustomOpenAIConfig _current = new()
    {
        Endpoint = string.Empty,
        ApiKey = string.Empty,
        ModelId = string.Empty
    };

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
