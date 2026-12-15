using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Application;

public sealed record TrimmedContext(List<ChatMessage> Messages, int DroppedMessages, int EstimatedTokens);

public static class TokenEstimator
{
    private const int PerMessageOverhead = 4;
    private const int CharsPerToken = 3;
    private const int TokensPerImage = 1_200;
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
                DataContent data => data.HasTopLevelMediaType("image") ? TokensPerImage : 0,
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

/// <summary>按真实用户提问切组裁剪上下文；工具截图合成消息跟随当前提问组，不会被单独拆成末尾组。</summary>
public static class AgentContextWindow
{
    public const string SyntheticImageFlag = "__synthetic_tool_image";

    public static TrimmedContext Trim(List<ChatMessage> messages, int? budgetTokens)
    {
        var total = TokenEstimator.Estimate(messages);
        if (budgetTokens is null or <= 0 || total <= budgetTokens.Value)
        {
            return new TrimmedContext(messages, 0, total);
        }

        var budget = budgetTokens.Value;
        var groups = Group(messages);
        var start = 0;

        while (total > budget && start < groups.Count - 1)
        {
            total -= groups[start].Tokens;
            start++;
        }

        if (start == 0)
        {
            return new TrimmedContext(messages, 0, total);
        }

        var kept = groups.Skip(start).SelectMany(g => g.Messages).ToList();
        return new TrimmedContext(kept, messages.Count - kept.Count, total);
    }

    private static List<MessageGroup> Group(List<ChatMessage> messages)
    {
        var groups = new List<MessageGroup>();
        MessageGroup? current = null;

        foreach (var message in messages)
        {
            var isSyntheticImage = message.AdditionalProperties?.ContainsKey(SyntheticImageFlag) == true;
            if (current is null || (message.Role == ChatRole.User && !isSyntheticImage))
            {
                current = new MessageGroup();
                groups.Add(current);
            }

            current.Add(message);
        }

        return groups;
    }

    private sealed class MessageGroup
    {
        public List<ChatMessage> Messages { get; } = [];
        public int Tokens { get; private set; }

        public void Add(ChatMessage message)
        {
            Messages.Add(message);
            Tokens += TokenEstimator.Estimate(message);
        }
    }
}
