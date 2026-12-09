using System.Reflection;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 插件基类：继承它、实现 <see cref="Metadata"/>，再把 <see cref="AgentToolAttribute"/>
/// 打在方法上，工具就被自动收进清单。
///
/// 工具集合是惰性扫描的：反射只在第一次访问时跑一次，之后复用。
/// 插件实例在宿主里是长生命周期的，扫描结果缓存起来比每次调用现扫省得多。
/// </summary>
public abstract class NativeToolPlugin
{
    private IReadOnlyList<INativeTool>? _tools;

    public abstract NativePluginMetadata Metadata { get; }

    public IReadOnlyList<INativeTool> Tools => _tools ??= DiscoverTools();

    /// <summary>生成清单。<paramref name="assemblyFile"/> 是程序集在包内的相对路径。</summary>
    public PluginManifestDocument Manifest(string assemblyFile = "") =>
        PluginManifestFactory.Create(Metadata, Tools, assemblyFile);

    /// <summary>默认实现是特性扫描；需要动态生成工具时覆写它。</summary>
    protected virtual IReadOnlyList<INativeTool> DiscoverTools() => AttributeToolDiscovery.Scan(this);
}

/// <summary>扫描 <see cref="AgentToolAttribute"/> 并装配成工具。</summary>
internal static class AttributeToolDiscovery
{
    public static IReadOnlyList<INativeTool> Scan(object plugin)
    {
        var type = plugin.GetType();
        var tools = new List<INativeTool>();

        foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            var attribute = method.GetCustomAttribute<AgentToolAttribute>();
            if (attribute is null) continue;

            tools.Add(MethodTool.Create(plugin, method, attribute));
        }

        if (tools.Count == 0)
        {
            throw new InvalidOperationException(
                $"插件类型 {type.Name} 没有任何 [AgentTool] 方法；" +
                "用特性式声明时至少需要一个，否则请改用 NativePluginBuilder。");
        }

        var duplicate = tools
            .GroupBy(tool => tool.Name, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
        {
            // 重名工具在模型侧表现为「两个同名函数」，调用哪个取决于端点实现——
            // 这种不确定必须在打包时失败，不能留到运行时。
            throw new InvalidOperationException($"插件 {type.Name} 里存在重复的工具名：{duplicate.Key}");
        }

        return tools;
    }
}
