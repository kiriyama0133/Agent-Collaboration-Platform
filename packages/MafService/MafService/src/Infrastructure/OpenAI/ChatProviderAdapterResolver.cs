using MafService.Application.Agent;

namespace MafService.Infrastructure.OpenAI;

/// <summary>
/// 只按端点与模型名认特征，不做探测：认不出就退回最保守的一组值.
/// 预算与输出上限是成本策略，不是模型的上下文上限——留出余量给工具结果和多轮累积.
/// </summary>
public sealed class ChatProviderAdapterResolver : IChatProviderAdapterResolver
{
    private static readonly ChatProviderAdapter Fallback = new("unknown", RequiresReasoningEcho: false, InputTokenBudget: 16_000, MaxOutputTokens: 4_096);

    public IChatProviderAdapter Resolve(string? endpoint, string? modelId)
    {
        var model = modelId ?? string.Empty;
        var target = $"{GetHost(endpoint)} {model}".ToLowerInvariant();

        if (target.Contains("deepseek", StringComparison.Ordinal))
        {
            // DeepSeek 官方接口既禁止回填 reasoning_content，也不支持 image_url（收到会 400）
            return new ChatProviderAdapter(
                "deepseek",
                RequiresReasoningEcho: false,
                InputTokenBudget: 24_000,
                MaxOutputTokens: 8_192,
                SupportsImageInput: false);
        }

        if (target.Contains("anthropic", StringComparison.Ordinal) || model.StartsWith("claude", StringComparison.OrdinalIgnoreCase))
        {
            return new ChatProviderAdapter("claude", RequiresReasoningEcho: true, InputTokenBudget: 32_000, MaxOutputTokens: 8_192);
        }

        if (target.Contains("googleapis", StringComparison.Ordinal) || model.StartsWith("gemini", StringComparison.OrdinalIgnoreCase))
        {
            return new ChatProviderAdapter("gemini", RequiresReasoningEcho: true, InputTokenBudget: 32_000, MaxOutputTokens: 8_192);
        }

        if (IsOpenAIReasoningModel(model))
        {
            return new ChatProviderAdapter("openai-reasoning", RequiresReasoningEcho: true, InputTokenBudget: 24_000, MaxOutputTokens: 8_192);
        }

        return Fallback;
    }

    private static bool IsOpenAIReasoningModel(string model)
        => model.StartsWith("o1", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("o3", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("o4", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase);

    private static string GetHost(string? endpoint)
        => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
}
