using MafService.Domain;

namespace MafService.Application.Exceptions;

// 还没有可用的搜索服务配置（缺 ApiKey），文案本身就是给用户看的
public sealed class SearchNotConfiguredException(string message) : DomainException(message);
