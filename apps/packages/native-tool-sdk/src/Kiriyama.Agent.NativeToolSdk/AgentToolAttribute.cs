namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 把一个方法标记成工具。
///
/// 方法签名只有几种合法形态（第一个参数永远是强类型参数对象）：
/// <code>
/// Task&lt;AgentToolResult&gt; ReadAsync(ReadFileArgs args, AgentToolContext context, CancellationToken ct);
/// string Read(ReadFileArgs args);
/// </code>
/// 之所以限制签名而不做「随便写、反射去猜」：插件是别人写的代码，
/// 猜错一次就是运行时的 <c>NullReferenceException</c>，不如在装配插件时直接报签名错误。
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AgentToolAttribute : Attribute
{
    public AgentToolAttribute(string name) => Name = name;

    public AgentToolAttribute(string name, string description)
    {
        Name = name;
        Description = description;
    }

    /// <summary>工具名，模型看到的就是它。同插件内唯一。</summary>
    public string Name { get; }

    /// <summary>描述。写清楚「什么时候该用它」比写清楚「它做了什么」更重要。</summary>
    public string? Description { get; set; }

    /// <summary>单工具级平台约束；留空继承插件。</summary>
    public string[]? Platforms { get; set; }

    /// <summary>单工具级客户端分流约束；留空继承插件。</summary>
    public string[]? AppIds { get; set; }
}
