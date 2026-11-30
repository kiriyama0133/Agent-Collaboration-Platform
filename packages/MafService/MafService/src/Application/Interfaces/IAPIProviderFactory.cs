using MafService.Contracts.OpenAI;
using Microsoft.Extensions.AI;

namespace MafService.Application.Interfaces;

public interface IAPIProviderFactory
{
    /// <summary>按配置建一个 OpenAI 兼容客户端；配置不可用（缺 Key / 地址不合法）时抛业务异常.</summary>
    IChatClient CreateCustomOpenAICompatibleClient(CustomOpenAIConfig config);
}
