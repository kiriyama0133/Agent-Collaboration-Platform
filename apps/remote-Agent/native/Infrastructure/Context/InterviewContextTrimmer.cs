using Maf.Agent.Application;
using Microsoft.Extensions.AI;

namespace Maf.Agent.Infrastructure;

/// <summary>
/// 基础设施层 Interview 专属上下文裁切器：
/// 重载默认滑动窗口策略，强制只保留末尾 N 条与当前面试题直接相关的消息，再委托内层预算裁切器做 Token 预算保护。
/// </summary>
public sealed class InterviewContextTrimmer(
    SlidingGroupContextTrimmer innerBudgetTrimmer,
    int maxTrailingMessages = 4) : IChatMessageContextTrimmer, ITurnContextTrimmer
{
    public TrimmedTurnContext Trim(IReadOnlyList<TurnMessage> messages, int? budgetTokens)
    {
        if (messages.Count == 0) return new TrimmedTurnContext([], 0, 0);

        var cap = Math.Max(1, maxTrailingMessages);
        List<TurnMessage> sliced;
        var droppedByWindow = 0;

        if (messages.Count > cap)
        {
            droppedByWindow = messages.Count - cap;
            sliced = messages.Skip(droppedByWindow).ToList();
        }
        else
        {
            sliced = messages as List<TurnMessage> ?? messages.ToList();
        }

        var budgeted = innerBudgetTrimmer.Trim(sliced, budgetTokens);
        return new TrimmedTurnContext(
            budgeted.Messages,
            droppedByWindow + budgeted.DroppedMessages,
            budgeted.EstimatedTokens);
    }

    public TrimmedChatContext Trim(IReadOnlyList<ChatMessage> messages, int? budgetTokens)
    {
        if (messages.Count == 0) return new TrimmedChatContext([], 0, 0);

        var cap = Math.Max(1, maxTrailingMessages);
        List<ChatMessage> sliced;
        var droppedByWindow = 0;

        if (messages.Count > cap)
        {
            droppedByWindow = messages.Count - cap;
            sliced = messages.Skip(droppedByWindow).ToList();
        }
        else
        {
            sliced = messages as List<ChatMessage> ?? messages.ToList();
        }

        var budgeted = innerBudgetTrimmer.Trim(sliced, budgetTokens);
        return new TrimmedChatContext(
            budgeted.Messages,
            droppedByWindow + budgeted.DroppedMessages,
            budgeted.EstimatedTokens);
    }
}
