namespace MafService.Application.Agent;

/// <summary>
/// 不同 provider 在协议层的要求差异都收在这里，runner 因此不需要知道自己在跟谁说话.
/// 只声明「必须不同」的东西，其余一律走通用路径.
/// </summary>
public interface IChatProviderAdapter
{
    string ProviderName { get; }

    /// <summary>
    /// 同一回合的工具循环里，思考块是否必须原样回填给下一轮。Anthropic / Gemini / OpenAI 推理模型的
    /// 思考块带着签名，不回填会 400 或质量断崖；DeepSeek 则明确禁止 reasoning_content 进请求.
    /// </summary>
    bool RequiresReasoningEcho { get; }

    /// <summary>单次请求允许的输入 token 预算（成本策略值，不是模型上下文上限）.</summary>
    int InputTokenBudget { get; }

    /// <summary>单次响应允许的输出 token 上限.</summary>
    int MaxOutputTokens { get; }
}

public sealed record ChatProviderAdapter(
    string ProviderName,
    bool RequiresReasoningEcho,
    int InputTokenBudget,
    int MaxOutputTokens) : IChatProviderAdapter;

public interface IChatProviderAdapterResolver
{
    /// <summary>按端点与模型名解析，拿不到特征就退回最保守的一组值.</summary>
    IChatProviderAdapter Resolve(string? endpoint, string? modelId);
}
