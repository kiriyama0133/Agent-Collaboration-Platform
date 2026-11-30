using MafService.Domain;

namespace MafService.Application.Exceptions;

// 还没有可用的模型接入配置（缺 ApiKey 之类），文案本身就是给用户看的。
public sealed class AiProviderNotConfiguredException(string message) : DomainException(message);
