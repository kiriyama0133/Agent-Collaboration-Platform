using MafService.Domain;

namespace MafService.Application.Exceptions;

// 搜索服务返回了非成功状态。消息直接进工具结果，模型会转述给用户，所以要写成给人看的话。
public sealed class SearchProviderException(string message) : DomainException(message);
