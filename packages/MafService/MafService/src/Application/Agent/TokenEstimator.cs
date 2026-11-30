using System.Text.Json;
using Microsoft.Extensions.AI;

namespace MafService.Application.Agent;

/// <summary>
/// 没有引入 tokenizer：CJK 字符按 1 token、其余按 1/3 token 估，结果系统性偏高。
/// 预算判断宁可早丢几条历史，也不能低估之后被端点用 context_length 打回来.
/// </summary>
public static class TokenEstimator
{
    private const int PerMessageOverhead = 4;
    private const int CharsPerToken = 3;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static int Estimate(IEnumerable<ChatMessage> messages) => messages.Sum(Estimate);

    public static int Estimate(ChatMessage message)
    {
        var tokens = PerMessageOverhead;

        foreach (var content in message.Contents)
        {
            tokens += content switch
            {
                TextContent text => EstimateText(text.Text),
                TextReasoningContent reasoning => EstimateText(reasoning.Text),
                FunctionCallContent call => EstimateText(call.Name) + EstimateText(JsonSerializer.Serialize(call.Arguments, JsonOptions)),
                FunctionResultContent result => EstimateText(result.Result?.ToString()),
                _ => 0
            };
        }

        return tokens;
    }

    public static int EstimateText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;

        var wide = 0;
        foreach (var ch in text)
        {
            if (ch >= '\u2E80') wide++;
        }

        var narrow = text.Length - wide;
        return wide + ((narrow + CharsPerToken - 1) / CharsPerToken);
    }
}
