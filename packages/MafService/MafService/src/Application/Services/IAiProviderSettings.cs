using MafService.Contracts.OpenAI;

namespace MafService.Application.Services;

// 当前生效的模型接入配置：ApiKey 只活在进程内存里，不落库、不回传前端。
// 配置本身不持有客户端——客户端按轮现建，配错了在发消息时以事件形式报出来，而不是在 DI 激活阶段崩掉。
public interface IAiProviderSettings
{
    CustomOpenAIConfig Current { get; }

    void Update(CustomOpenAIConfig config);
}
