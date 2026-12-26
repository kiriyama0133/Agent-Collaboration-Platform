using Maf.Agent.Application;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层默认滑动分组上下文裁切器：
/// 同时支持应用层 <see cref="ITurnContextTrimmer"/>（纯 <see cref="TurnMessage"/>）与中间件层 <see cref="IChatMessageContextTrimmer"/>（AI SDK <see cref="ChatMessage"/>）。
/// </summary>
public sealed class SlidingGroupContextTrimmer(ITokenEstimator tokenEstimator)
    : IChatMessageContextTrimmer, ITurnContextTrimmer
{
    public TrimmedTurnContext Trim(IReadOnlyList<TurnMessage> messages, int? budgetTokens)
    {
        var list = messages as List<TurnMessage> ?? messages.ToList();
        var chatMessages = AgentMessageFactory.BuildMessages(list);
        var total = tokenEstimator.Estimate(chatMessages);
        if (budgetTokens is null or <= 0 || total <= budgetTokens.Value)
        {
            return new TrimmedTurnContext(list, 0, total);
        }

        var budget = budgetTokens.Value;
        var groups = GroupTurnMessages(list, chatMessages);
        var start = 0;
        while (total > budget && start < groups.Count - 1)
        {
            total -= groups[start].Tokens;
            start++;
        }

        if (start == 0)
        {
            return new TrimmedTurnContext(list, 0, total);
        }

        var kept = groups.Skip(start).SelectMany(g => g.Messages).ToList();
        return new TrimmedTurnContext(kept, list.Count - kept.Count, total);
    }

    public TrimmedChatContext Trim(IReadOnlyList<ChatMessage> messages, int? budgetTokens)
    {
        var list = messages as List<ChatMessage> ?? messages.ToList();
        var total = tokenEstimator.Estimate(list);
        if (budgetTokens is null or <= 0 || total <= budgetTokens.Value)
        {
            return new TrimmedChatContext(list, 0, total);
        }

        var budget = budgetTokens.Value;
        var groups = GroupChatMessages(list);
        var start = 0;

        while (total > budget && start < groups.Count - 1)
        {
            total -= groups[start].Tokens;
            start++;
        }

        if (start == 0)
        {
            return new TrimmedChatContext(list, 0, total);
        }

        var kept = groups.Skip(start).SelectMany(g => g.Messages).ToList();
        return new TrimmedChatContext(kept, list.Count - kept.Count, total);
    }

    private List<TurnGroup> GroupTurnMessages(List<TurnMessage> messages, List<ChatMessage> chatMessages)
    {
        var groups = new List<TurnGroup>();
        TurnGroup? current = null;

        for (var i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            var isUser = !string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase);
            if (current is null || isUser)
            {
                current = new TurnGroup();
                groups.Add(current);
            }

            current.Messages.Add(message);
            current.Tokens += tokenEstimator.Estimate(chatMessages[i]);
        }

        return groups;
    }

    private List<ChatGroup> GroupChatMessages(List<ChatMessage> messages)
    {
        var groups = new List<ChatGroup>();
        ChatGroup? current = null;

        foreach (var message in messages)
        {
            var isSyntheticImage = message.AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true;
            if (current is null || (message.Role == ChatRole.User && !isSyntheticImage))
            {
                current = new ChatGroup(tokenEstimator);
                groups.Add(current);
            }

            current.Add(message);
        }

        return groups;
    }

    private sealed class TurnGroup
    {
        public List<TurnMessage> Messages { get; } = [];
        public int Tokens { get; set; }
    }

    private sealed class ChatGroup(ITokenEstimator estimator)
    {
        public List<ChatMessage> Messages { get; } = [];
        public int Tokens { get; private set; }

        public void Add(ChatMessage message)
        {
            Messages.Add(message);
            Tokens += estimator.Estimate(message);
        }
    }
}
