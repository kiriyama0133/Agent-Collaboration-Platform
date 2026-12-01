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
}
