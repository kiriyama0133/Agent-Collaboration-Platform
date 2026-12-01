namespace MafService.Domain.Conversations;

/// <summary>
/// 会话的默认归属。Chat 用它，agent 工作区用项目 id——
/// 会话列表、前端工具集、回合策略都靠这个值区分。
/// </summary>
public static class ConversationAgents
{
    public const string Default = "maf-assistant";
}
