using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json.Nodes;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 特性式工具：把一个带 <see cref="AgentToolAttribute"/> 的方法包成 <see cref="INativeTool"/>。
///
/// 反射只发生在装配阶段（<see cref="AgentToolAttribute"/> 扫描一次），
/// 执行时是一次 <c>MethodInfo.Invoke</c> —— 相较之下，如果每个工具都现拼委托，
/// 就要处理泛型绑定、异步包装、异常解包三套代码，反而更绕。
/// </summary>
internal sealed class MethodTool : INativeTool
{
    private readonly object _instance;
    private readonly MethodInfo _method;
    private readonly Type? _argumentsType;
    private readonly IReadOnlyList<string> _required;
    private readonly bool _takesContext;
    private readonly bool _takesToken;

    private MethodTool(
        object instance,
        MethodInfo method,
        AgentToolAttribute attribute,
        Type? argumentsType,
        IReadOnlyList<string> required,
        bool takesContext,
        bool takesToken)
    {
        _instance = instance;
        _method = method;
        _argumentsType = argumentsType;
        _required = required;
        _takesContext = takesContext;
        _takesToken = takesToken;

        Name = attribute.Name;
        Description = attribute.Description ?? method.Name;
        Platforms = attribute.Platforms;
        AppIds = attribute.AppIds;

        ParametersSchema = argumentsType is null
            ? new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }
            : ToolSchema.For(argumentsType);
    }

    public string Name { get; }

    public string Description { get; }

    public IReadOnlyList<string>? Platforms { get; }

    public IReadOnlyList<string>? AppIds { get; }

    public JsonNode ParametersSchema { get; }

    public static MethodTool Create(object instance, MethodInfo method, AgentToolAttribute attribute)
    {
        var parameters = method.GetParameters();
        var label = $"{instance.GetType().Name}.{method.Name}";

        if (method.IsStatic)
        {
            throw new InvalidOperationException($"工具方法 \"{label}\" 必须是实例方法。");
        }

        if (!IsSupportedReturn(method.ReturnType))
        {
            throw new InvalidOperationException(
                $"工具方法 \"{label}\" 的返回类型不支持：{method.ReturnType.Name}。" +
                "允许 AgentToolResult、Task<AgentToolResult>、string、Task<string>、void、Task。");
        }

        // 参数约定：第一个是强类型参数对象（可省），其后只允许 AgentToolContext 与 CancellationToken，
        // 且必须按这个顺序——顺序固定，宿主就不用为每个工具记录一套位置映射。
        var takesContext = false;
        var takesToken = false;

        for (var index = 1; index < parameters.Length; index += 1)
        {
            var type = parameters[index].ParameterType;

            if (type == typeof(AgentToolContext))
            {
                if (takesContext || takesToken)
                {
                    throw new InvalidOperationException($"工具方法 \"{label}\" 的 AgentToolContext 位置不合法。");
                }

                takesContext = true;
                continue;
            }

            if (type == typeof(CancellationToken))
            {
                if (takesToken)
                {
                    throw new InvalidOperationException($"工具方法 \"{label}\" 只能有一个 CancellationToken。");
                }

                takesToken = true;
                continue;
            }

            throw new InvalidOperationException(
                $"工具方法 \"{label}\" 的参数 \"{parameters[index].Name}\" 类型不支持：{type.Name}。" +
                "除参数对象外，只允许 AgentToolContext 与 CancellationToken。");
        }

        var argumentsType = parameters.Length > 0 ? parameters[0].ParameterType : null;

        if (argumentsType is not null && (argumentsType.IsPrimitive || argumentsType == typeof(string)))
        {
            throw new InvalidOperationException(
                $"工具方法 \"{label}\" 的第一个参数必须是参数对象类型（不要用基元类型或字符串）。");
        }

        var schema = argumentsType is null ? null : ToolSchema.For(argumentsType);
        var required = schema is null ? [] : ToolSchema.RequiredKeys((JsonObject)schema);

        return new MethodTool(instance, method, attribute, argumentsType, required, takesContext, takesToken);
    }

    public async Task<AgentToolResult> InvokeAsync(
        JsonNode? arguments,
        AgentToolContext context,
        CancellationToken cancellationToken = default)
    {
        var callArguments = new object?[_method.GetParameters().Length];

        if (_argumentsType is not null)
        {
            callArguments[0] = ToolArguments.Bind(_argumentsType, arguments, Name, _required);
        }

        var cursor = 1;
        if (_takesContext) callArguments[cursor++] = context;
        if (_takesToken) callArguments[cursor] = cancellationToken;

        object? raw;
        try
        {
            raw = _method.Invoke(_instance, callArguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // 反射会把工具自己抛的异常裹一层。原样解开，否则宿主看到的全是
            // "Exception has been thrown by the target of an invocation"，拿不到真正原因。
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        return await ConvertAsync(raw);
    }

    private async Task<AgentToolResult> ConvertAsync(object? raw)
    {
        switch (raw)
        {
            case null:
                return AgentToolResult.Text(string.Empty);

            case AgentToolResult result:
                return result;

            case string text:
                return AgentToolResult.Text(text);

            case Task<AgentToolResult> task:
                return await task;

            case Task<string> task:
                return AgentToolResult.Text(await task);

            case Task task:
                await task;
                return AgentToolResult.Text(string.Empty);

            case ValueTask<AgentToolResult> valueTask:
                return await valueTask;

            default:
                throw new AgentToolException(
                    $"工具 \"{Name}\" 返回了不支持的类型：{raw.GetType().Name}");
        }
    }

    private static bool IsSupportedReturn(Type type) =>
        type == typeof(void)
        || type == typeof(string)
        || type == typeof(Task)
        || type == typeof(Task<string>)
        || type == typeof(Task<AgentToolResult>)
        || type == typeof(ValueTask<AgentToolResult>)
        || type == typeof(AgentToolResult);
}
