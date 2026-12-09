using System.Text.Json.Nodes;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 一个可被模型调用的工具。
///
/// 抽象成接口而不是基类：作者既可以用 <see cref="AgentToolAttribute"/> 声明，
/// 也可以用 <see cref="NativePluginBuilder"/> 登记委托，还可以自己实现这个接口
/// 把参数校验换成完全自定义的（比如把 JSON Schema 从别处生成）。宿主要的东西只有三样——
/// 名字、描述、参数 Schema——加一个能跑的函数。
/// </summary>
public interface INativeTool
{
    string Name { get; }

    string Description { get; }

    /// <summary>覆盖插件级的平台约束；<c>null</c> 表示继承插件。</summary>
    IReadOnlyList<string>? Platforms { get; }

    /// <summary>覆盖插件级的客户端分流约束；<c>null</c> 表示继承插件。</summary>
    IReadOnlyList<string>? AppIds { get; }

    /// <summary>标准 JSON Schema（<c>type: object</c>），直接喂给模型做函数声明。</summary>
    JsonNode ParametersSchema { get; }

    /// <summary>
    /// 执行工具。<paramref name="arguments"/> 是模型给的原始 JSON，可能缺字段、可能类型不对——
    /// 校验是<em>工具自己的</em>责任，不是宿主的。可预期的失败抛 <see cref="AgentToolException"/>。
    /// </summary>
    Task<AgentToolResult> InvokeAsync(
        JsonNode? arguments,
        AgentToolContext context,
        CancellationToken cancellationToken = default);
}
