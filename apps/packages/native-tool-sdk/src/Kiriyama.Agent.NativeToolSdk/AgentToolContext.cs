using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 工具执行时宿主交给插件的一切。
///
/// 插件拿不到 <c>IServiceProvider</c> 的全部能力，只能拿到宿主明确放行的几样：
/// 日志、用户配置、工作区路径、插件自己的安装目录。这是「原生」的含义——
/// 插件跑在宿主的同一进程里，权限边界只能靠接口来收窄。
/// </summary>
public sealed class AgentToolContext
{
    /// <summary>没有任何宿主服务的空上下文。单元测试与本地试跑用它。</summary>
    public static AgentToolContext Empty { get; } = new();

    /// <summary>宿主日志。插件不得用 <c>Console</c> 直接输出：桌面壳的 stdout 是壳自己的诊断通道。</summary>
    public ILogger Logger { get; init; } = NullLogger.Instance;

    /// <summary>用户在宿主设置面板里填的配置值（原始 JSON）。</summary>
    public JsonObject Config { get; init; } = [];

    /// <summary>当前激活项目的工作区绝对路径；没有激活项目时为 <c>null</c>。</summary>
    public string? WorkspaceDir { get; init; }

    /// <summary>
    /// 插件安装目录的绝对路径。
    ///
    /// 插件随包携带的资源（模板、词典、脚本）都相对它定位；
    /// 用 <see cref="PluginFile"/> 拼路径，不要自己拼字符串。
    /// </summary>
    public string? PluginDirectory { get; init; }

    /// <summary>宿主放行的服务（可选）。宿主没注入时为空，插件必须自己降级。</summary>
    public IServiceProvider? Services { get; init; }

    /// <summary>读一个字符串配置。</summary>
    public string? String(string key, string? fallback = null)
    {
        var node = Raw(key);
        if (node is not JsonValue value) return fallback;

        return value.TryGetValue<string>(out var text) ? text : fallback;
    }

    /// <summary>
    /// 读一个数值配置（用户在设置面板里填的往往是字符串，这里一并解析）。
    ///
    /// 先折成 <c>JsonElement</c> 再读，而不是直接 <c>TryGetValue&lt;double&gt;</c>：
    /// <c>JsonValue</c> 有两种实现——代码里 <c>["maxBytes"] = 65536</c> 造出来的是
    /// <c>JsonValue&lt;int&gt;</c>，从清单 JSON 解析出来的是 <c>JsonElement</c> 包着的数。
    /// 前者对 <c>double</c> 的类型询问会返回 false，于是同一份配置「从文件读」能用、
    /// 「从代码传」就静默回落到默认值——这种差异不该由插件的调用方去记。
    /// </summary>
    public double? Number(string key, double? fallback = null)
    {
        var node = Raw(key);
        if (node is null) return fallback;

        var element = JsonSerializer.SerializeToElement(node);

        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var number))
        {
            return number;
        }

        if (element.ValueKind == JsonValueKind.String &&
            double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return fallback;
    }

    /// <summary>读一个布尔配置。</summary>
    public bool? Bool(string key, bool? fallback = null)
    {
        var node = Raw(key);
        if (node is not JsonValue value) return fallback;

        if (value.TryGetValue<bool>(out var flag)) return flag;
        if (value.TryGetValue<string>(out var text) && bool.TryParse(text, out var parsed)) return parsed;

        return fallback;
    }

    /// <summary>
    /// 把插件包内的相对路径解析成绝对路径，并拒绝越界。
    ///
    /// 和宿主的规则一致：<c>../</c> 一律拒绝。插件包是外部输入，
    /// 它声明的资源路径不能成为读任意文件的口子。
    /// </summary>
    public string PluginFile(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(PluginDirectory))
        {
            throw new AgentToolException("当前上下文没有插件目录，无法定位随包资源。");
        }

        var root = Path.GetFullPath(PluginDirectory);
        var full = Path.GetFullPath(Path.Combine(root, relativePath));

        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !string.Equals(full, root, StringComparison.Ordinal))
        {
            throw new AgentToolException($"插件资源路径越界：{relativePath}");
        }

        return full;
    }

    private JsonNode? Raw(string key) =>
        Config.TryGetPropertyValue(key, out var node) ? node : null;
}
