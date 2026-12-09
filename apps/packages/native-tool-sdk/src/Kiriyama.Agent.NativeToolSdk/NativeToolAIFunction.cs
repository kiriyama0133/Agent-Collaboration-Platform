using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 把原生工具接到 Microsoft Agent Framework 的函数调用协议上。
///
/// MAF（<c>Microsoft.Agents.AI</c>）只认 <see cref="AIFunction"/>；而插件作者
/// 手里的是 <see cref="INativeTool"/>。这一层就是两者的接缝，也刻意做得很薄：
/// 参数转 JSON、执行、把正文交回去。任何策略（重试、超时、权限、审计）都属于宿主，
/// 不属于适配层——否则同一个插件在「接入 MAF」和「被宿主直接调用」时行为会不一致。
/// </summary>
internal sealed class NativeToolAIFunction : AIFunction
{
    private readonly INativeTool _tool;
    private readonly AgentToolContext _context;
    private readonly JsonElement _schema;

    public NativeToolAIFunction(INativeTool tool, AgentToolContext context)
    {
        _tool = tool;
        _context = context;

        // AIFunction.JsonSchema 是 JsonElement：它要求调用方持有存活期覆盖整个函数生命周期的文档，
        // 所以这里 Clone 一份，避免依赖临时 JsonDocument。
        using var document = JsonDocument.Parse(tool.ParametersSchema.ToJsonString());
        _schema = document.RootElement.Clone();
    }

    public override string Name => _tool.Name;

    public override string Description => _tool.Description;

    public override JsonElement JsonSchema => _schema;

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToNode(arguments, ToolSchema.SerializerOptions) as JsonObject
            ?? [];

        var result = await _tool.InvokeAsync(payload, _context, cancellationToken).ConfigureAwait(false);

        // 错误也作为正文返回：模型需要读到自己错在哪才有机会自我纠正。
        // 抛异常只会让整轮调用失败，而工具失败的绝大多数原因是参数问题，不是程序崩了。
        return result.Content;
    }
}

/// <summary>把插件/工具导出为 MAF 的 <see cref="AIFunction"/>。</summary>
public static class NativeToolAgentExtensions
{
    /// <summary>插件里的全部工具。</summary>
    public static IReadOnlyList<AIFunction> AsAIFunctions(this NativeToolPlugin plugin, AgentToolContext context) =>
        plugin.Tools.Select(tool => tool.AsAIFunction(context)).ToArray();

    public static AIFunction AsAIFunction(this INativeTool tool, AgentToolContext context) =>
        new NativeToolAIFunction(tool, context);
}
