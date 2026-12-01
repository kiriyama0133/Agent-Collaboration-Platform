using System.Text;
using MafService.Application.Boundaries.Conversations;
using MafService.Domain.Conversations;
using Microsoft.Extensions.AI;

namespace MafService.Application.Agent;

/// <summary>
/// 一个回合跨 yield 传递的可变状态。迭代器方法不能带 out/ref，这些数据只能挂在引用对象上。
/// 只存状态，不做判断——轮数、截断、预算都留在调用方，方便单测直接构造。
/// </summary>
internal sealed class TurnTranscript(List<ChatMessage> messages)
{
    public List<ChatMessage> Messages { get; private set; } = messages;

    public List<ChatTraceStep> Steps { get; } = [];

    public StringBuilder Answer { get; } = new();

    /// <summary>本轮模型请求的工具；<see cref="BeginRound"/> 时清空。</summary>
    public List<FunctionCallContent> Calls { get; } = [];

    /// <summary>原始思考块：需要回填的 provider 会校验它带来的签名，不能重新拼。</summary>
    public List<AIContent> Reasoning { get; } = [];

    public TokenUsage Usage { get; set; } = TokenUsage.Zero;

    public TokenUsage? RoundUsage { get; set; }

    public int FailedCalls { get; private set; }

    public int SucceededCalls { get; private set; }

    /// <summary>连续多少轮一个工具都没成功，用来打断「对着坏工具反复重试」的循环。</summary>
    public int IdleRounds { get; set; }

    public void BeginRound()
    {
        Calls.Clear();
        Reasoning.Clear();
        RoundUsage = null;
        FailedCalls = 0;
        SucceededCalls = 0;
    }

    public void RecordToolResult(bool failed)
    {
        if (failed) FailedCalls++;
        else SucceededCalls++;
    }

    public void Replace(List<ChatMessage> next) => Messages = next;
}
