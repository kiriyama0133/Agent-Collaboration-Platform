using MafService.Application.Exceptions;
using MafService.Contracts.OpenAI;

namespace MafService.Infrastructure.OpenAI;

// 配置可用性检查：保存时和建客户端时都走这里，保证两边判据一致。
// 启动时允许缺 ApiKey（要等用户在设置页填），但真正发请求前必须补齐。
internal static class AiProviderConfigGuard
{
    public static void EnsureUsable(CustomOpenAIConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (!Uri.TryCreate(config.Endpoint, UriKind.Absolute, out _))
        {
            throw new InputValidationException("Base URL 不是合法的地址，请检查设置里的接口地址");
        }

        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new AiProviderNotConfiguredException("尚未配置 API Key，请在设置 → 模型中填写后再试");
        }

        if (string.IsNullOrWhiteSpace(config.ModelId))
        {
            throw new InputValidationException("模型 ID 不能为空，请检查设置");
        }
    }
}
