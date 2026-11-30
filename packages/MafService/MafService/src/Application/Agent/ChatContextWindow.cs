using Microsoft.Extensions.AI;

namespace MafService.Application.Agent;

public sealed record TrimmedContext(List<ChatMessage> Messages, int DroppedMessages, int EstimatedTokens);

/// <summary>
/// 按 token 预算裁剪历史。切「组」而不是单条丢：tool 消息脱离它的 function call 之后端点会直接 400.
/// </summary>
public static class ChatContextWindow
{
    public static TrimmedContext Trim(List<ChatMessage> messages, int budgetTokens)
    {
        var total = TokenEstimator.Estimate(messages);
        if (total <= budgetTokens)
        {
            return new TrimmedContext(messages, 0, total);
        }

        var groups = Group(messages);
        var start = 0;

        // 永远留下最后一组：那是本轮提问连同它的工具往返，丢了就没得答了。
        // 单组本身就超预算（用户贴了一整篇长文）时不做牺牲，由调用方拒绝这一轮.
        while (total > budgetTokens && start < groups.Count - 1)
        {
            total -= groups[start].Tokens;
            start++;
        }

        if (start == 0)
        {
            return new TrimmedContext(messages, 0, total);
        }

        var kept = groups.Skip(start).SelectMany(group => group.Messages).ToList();
        return new TrimmedContext(kept, messages.Count - kept.Count, total);
    }

    private static List<MessageGroup> Group(List<ChatMessage> messages)
    {
        var groups = new List<MessageGroup>();
        MessageGroup? current = null;

        foreach (var message in messages)
        {
            // user 消息开启新的一组：一个提问连同它的回答与工具往返是一组
            if (current is null || message.Role == ChatRole.User)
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
