using System.Text.Json;
using Maf.Agent.Application;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层默认启发式 Token 估算器（无需外置 tokenizer 词表文件，零 I/O 开销）。
/// </summary>
public sealed class HeuristicTokenEstimator : ITokenEstimator
{
    private const int PerMessageOverhead = 4;
    private const int CharsPerToken = 3;
    private const int TokensPerImage = 1_200;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public int Estimate(IEnumerable<ChatMessage> messages) => messages.Sum(Estimate);

    public int Estimate(ChatMessage message)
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
                DataContent data => data.HasTopLevelMediaType("image") ? TokensPerImage : 0,
                _ => 0
            };
        }

        return tokens;
    }

    public int EstimateText(string? text)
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
