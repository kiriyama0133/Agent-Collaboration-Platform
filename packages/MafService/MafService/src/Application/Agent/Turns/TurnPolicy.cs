using MafService.Domain.Conversations;

namespace MafService.Application.Agent;

/// <summary>
/// 一个回合允许模型跑几轮工具。Chat 与 Agent 的差异全部收在这里，其余机制完全共用：
/// Chat 只有服务端工具（搜索、时间），一轮工具就够；Agent 要 list → write → 校验，
/// 而且模型会对着坏工具反复重试，所以除了轮数还要有「连续空转」这道闸。
/// </summary>
/// <param name="MaxRounds">最多允许的模型往返轮数，只负责兜住成本上限。</param>
/// <param name="MaxIdleRounds">连续多少轮「有失败且零成功」就中止；0 表示不启用。</param>
/// <param name="AllowClientTools">是否接受前端上报的工具。Chat 关掉，属于纵深防御：即使连接上误注册了文件工具也不会进 prompt。</param>
public sealed record TurnPolicy(int MaxRounds, int MaxIdleRounds, bool AllowClientTools)
{
    /// <summary>前端可以调的轮数上限。再高的请求一律夹回来，成本闸不能由调用方拆掉。</summary>
    public const int MaxRoundsCeiling = 100;

    public static readonly TurnPolicy Chat = new(MaxRounds: 4, MaxIdleRounds: 0, AllowClientTools: false);

    public static readonly TurnPolicy Agent = new(MaxRounds: 12, MaxIdleRounds: 3, AllowClientTools: true);

    /// <summary>
    /// 归属决定策略：默认 agent 是 Chat，其余 agentId（项目 id）都是工作区。
    /// <para>
    /// <paramref name="maxRounds"/> 是前端按本机设置给的轮数，只对 Agent 生效——
    /// Chat 没有工具循环可放，放开只会让一次闲聊变成账单事故。
    /// 非正值或缺失都退回策略默认值。
    /// </para>
    /// </summary>
    public static TurnPolicy For(string agentId, int? maxRounds = null)
    {
        if (string.Equals(agentId, ConversationAgents.Default, StringComparison.Ordinal)) return Chat;
        if (maxRounds is not > 0) return Agent;

        return Agent with { MaxRounds = Math.Min(maxRounds.Value, MaxRoundsCeiling) };
    }
}
