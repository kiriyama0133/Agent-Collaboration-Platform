using System.Reflection;
using System.Runtime.Loader;
using MafService.Application.Mcp;
using Microsoft.Extensions.Logging;

namespace MafService.Infrastructure.Mcp;

/// <summary>
/// 启动时从插件目录动态扫描 DLL，发现并实例化所有实现 <see cref="IMcpPlugin"/> 的扩展。
/// 单个插件损坏或依赖缺失只记日志，绝不拖垮主服务启动。
/// </summary>
public static class McpPluginLoader
{
    public const string DefaultRelativeFolder = "plugins/mcp";

    public static int LoadFromDirectory(
        IMcpPluginRegistry registry,
        string? pluginDirectory,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(registry);

        var directory = string.IsNullOrWhiteSpace(pluginDirectory)
            ? Path.Combine(AppContext.BaseDirectory, DefaultRelativeFolder)
            : pluginDirectory;

        if (!Directory.Exists(directory))
        {
            logger?.LogInformation("MCP plugin directory does not exist, skipping dynamic load: {Directory}", directory);
            return 0;
        }

        var loaded = 0;

        foreach (var dllPath in Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories))
        {
            try
            {
                var context = new PluginLoadContext(dllPath);
                var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(dllPath));

                var pluginTypes = assembly
                    .GetExportedTypes()
                    .Where(type =>
                        !type.IsAbstract
                        && !type.IsInterface
                        && typeof(IMcpPlugin).IsAssignableFrom(type)
                        && type.GetConstructor(Type.EmptyTypes) is not null);

                foreach (var pluginType in pluginTypes)
                {
                    if (Activator.CreateInstance(pluginType) is IMcpPlugin plugin)
                    {
                        registry.Register(plugin);
                        loaded++;
                        logger?.LogInformation(
                            "Loaded MCP plugin {PluginId} ({DisplayName}) from {Assembly}",
                            plugin.Descriptor.Id,
                            plugin.Descriptor.DisplayName,
                            Path.GetFileName(dllPath));
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to load MCP plugin assembly: {DllPath}", dllPath);
            }
        }

        return loaded;
    }

    private sealed class PluginLoadContext(string pluginPath) : AssemblyLoadContext(isCollectible: false)
    {
        private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // 主程序已加载的共享契约（如 MafService.Application / Microsoft.Extensions.AI.Abstractions）直接复用默认上下文，
            // 避免同一个接口类型在不同 ALC 中不相等导致 IsAssignableFrom 失败
            var defaultLoaded = Default.Assemblies.FirstOrDefault(a =>
                string.Equals(a.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase));
            if (defaultLoaded is not null)
            {
                return defaultLoaded;
            }

            var resolvedPath = _resolver.ResolveAssemblyToPath(assemblyName);
            return resolvedPath is not null ? LoadFromAssemblyPath(resolvedPath) : null;
        }
    }
}
