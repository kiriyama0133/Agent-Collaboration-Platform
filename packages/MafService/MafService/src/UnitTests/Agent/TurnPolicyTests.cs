using MafService.Application.Agent;
using MafService.Domain.Conversations;
using Xunit;

namespace MafService.UnitTests.Agent;

/// <summary>
/// Chat 与 Agent 的差异只应存在于策略里：Chat 不接前端工具（文件工具绝不能进普通聊天），
/// 也只需要很少的轮数；项目工作区才放开长回合。
/// </summary>
public sealed class TurnPolicyTests
{
    [Fact]
    public void DefaultAgent_IsChatPolicy_AndRejectsClientTools()
    {
        var policy = TurnPolicy.For(ConversationAgents.Default);

        Assert.Same(TurnPolicy.Chat, policy);
        Assert.False(policy.AllowClientTools);
    }

    [Fact]
    public void ProjectAgent_GetsAgentPolicy_WithLongerBudget()
    {
        var policy = TurnPolicy.For("p_17833aa103ff");

        Assert.Same(TurnPolicy.Agent, policy);
        Assert.True(policy.AllowClientTools);
        Assert.True(policy.MaxRounds > TurnPolicy.Chat.MaxRounds);
        Assert.True(policy.MaxIdleRounds > 0);
    }

    [Fact]
    public void RequestedRounds_OverridesAgentBudget()
    {
        var policy = TurnPolicy.For("p_17833aa103ff", 50);

        Assert.Equal(50, policy.MaxRounds);
        // 只改轮数：空转闸与前端工具权限属于策略，不由调用方决定
        Assert.True(policy.AllowClientTools);
        Assert.Equal(TurnPolicy.Agent.MaxIdleRounds, policy.MaxIdleRounds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void NonPositiveRounds_FallsBackToPolicyDefault(int requested)
    {
        Assert.Same(TurnPolicy.Agent, TurnPolicy.For("p_17833aa103ff", requested));
    }

    [Fact]
    public void RequestedRounds_AreCappedAtCeiling()
    {
        var policy = TurnPolicy.For("p_17833aa103ff", 10_000);

        Assert.Equal(TurnPolicy.MaxRoundsCeiling, policy.MaxRounds);
    }

    [Fact]
    public void ChatPolicy_IgnoresRequestedRounds()
    {
        // Chat 没有工具循环可放，放开只会让一次闲聊变成账单事故
        Assert.Same(TurnPolicy.Chat, TurnPolicy.For(ConversationAgents.Default, 80));
    }
}
