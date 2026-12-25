using Maf.Agent.Application;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层默认滑动分组上下文裁切器：
/// 按真实用户提问切组裁剪上下文；工具截图合成消息跟随当前提问组，不会被单独拆成末尾组。
/// </summary>
public sealed class SlidingGroupContextTrimmer(ITokenEstimator tokenEstimator) : IContextWindowTrimmer
{
    public TrimmedContext Trim(IReadOnlyList<ChatMessage> messages, int? budgetTokens)
    {
        var list = messages as List<ChatMessage> ?? messages.ToList();
        var total = tokenEstimator.Estimate(list);
        if (budgetTokens is null or <= 0 || total <= budgetTokens.Value)
        {
            return new TrimmedContext(list, 0, total);
        }

        var budget = budgetTokens.Value;
        var groups = Group(list);
        var start = 0;

        while (total > budget && start < groups.Count - 1)
        {
            total -= groups[start].Tokens;
            start++;
        }

        if (start == 0)
        {
            return new TrimmedContext(list, 0, total);
        }

        var kept = groups.Skip(start).SelectMany(g => g.Messages).ToList();
        return new TrimmedContext(kept, list.Count - kept.Count, total);
    }

    private List<MessageGroup> Group(List<ChatMessage> messages)
    {
        var groups = new List<MessageGroup>();
        MessageGroup? current = null;

        foreach (var message in messages)
        {
            var isSyntheticImage = message.AdditionalProperties?.ContainsKey(ContextMetadataKeys.SyntheticImageFlag) == true;
            if (current is null || (message.Role == ChatRole.User && !isSyntheticImage))
            {
                current = new MessageGroup(tokenEstimator);
                groups.Add(current);
            }

            current.Add(message);
        }

        return groups;
    }

    private sealed class MessageGroup(ITokenEstimator estimator)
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
