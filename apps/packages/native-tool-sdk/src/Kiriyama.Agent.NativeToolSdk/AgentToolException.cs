namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 插件里的可预期失败：参数不合法、路径越界、外部服务拒绝……
///
/// 与「程序 bug」的区别在于模型能不能自己纠正。这类异常宿主会把它变成一条
/// 工具结果返回给模型（而不是让整个 agent 轮次崩掉），所以消息必须写清楚
/// 「哪个参数、错在哪、应该怎么给」。
/// </summary>
public sealed class AgentToolException : Exception
{
    public AgentToolException(string message) : base(message)
    {
    }

    public AgentToolException(string message, Exception inner) : base(message, inner)
    {
    }
}
