using System.Text.Json.Nodes;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 用委托实现的工具（<see cref="NativePluginBuilder"/> 的产物）。
///
/// 与特性式声明相比，它没有反射开销，也不需要方法签名符合某套约定，
/// 适合「工具参数在运行时才知道」「一个插件由配置驱动生成多个工具」的场景。
/// </summary>
internal sealed class DelegateTool<TArgs> : INativeTool where TArgs : class
{
    private readonly Func<TArgs, AgentToolContext, CancellationToken, Task<AgentToolResult>> _execute;

    private readonly IReadOnlyList<string> _required;

    public DelegateTool(
        string name,
        string description,
        Func<TArgs, AgentToolContext, CancellationToken, Task<AgentToolResult>> execute,
        IReadOnlyList<string>? platforms = null,
        IReadOnlyList<string>? appIds = null)
    {
        Name = name;
        Description = description;
        _execute = execute;
        Platforms = platforms;
        AppIds = appIds;

        // 无参工具的 Schema 要显式写出空 properties：导出器对「没有属性」的类型
        // 会直接省掉 properties，模型看到的是「参数未知」而不是「没有参数」
        ParametersSchema = typeof(TArgs) == typeof(NoArguments)
            ? new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }
            : ToolSchema.For<TArgs>();

        _required = ToolSchema.RequiredKeys((JsonObject)ParametersSchema);
    }

    public string Name { get; }

    public string Description { get; }

    public IReadOnlyList<string>? Platforms { get; }

    public IReadOnlyList<string>? AppIds { get; }

    public JsonNode ParametersSchema { get; }

    public Task<AgentToolResult> InvokeAsync(
        JsonNode? arguments,
        AgentToolContext context,
        CancellationToken cancellationToken = default)
    {
        var args = ToolArguments.Bind<TArgs>(arguments, Name, _required);
        return _execute(args, context, cancellationToken);
    }
}
