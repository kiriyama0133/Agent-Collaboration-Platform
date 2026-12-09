namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 从元数据 + 工具集合生成清单。三个来源（特性扫描、委托构建、自定义实现）
/// 都收敛到这里，所以「插件长什么样」只有一处定义。
/// </summary>
public static class PluginManifestFactory
{
    /// <param name="metadata">插件元数据。</param>
    /// <param name="tools">已装配好的工具集合。</param>
    /// <param name="assemblyFile">
    /// 程序集在包内的相对路径（如 <c>lib/Contoso.Tools.dll</c>）。
    /// 传空字符串表示「还没打包」，此时清单里不写 <c>tools[].file</c>。
    /// </param>
    public static PluginManifestDocument Create(
        NativePluginMetadata metadata,
        IReadOnlyList<INativeTool> tools,
        string assemblyFile = "")
    {
        var guid = metadata.Guid ?? PluginGuid.For(metadata.Id, metadata.Version);

        var entries = new List<ManifestToolEntry>(tools.Count);
        foreach (var tool in tools)
        {
            entries.Add(new ManifestToolEntry
            {
                Name = tool.Name,
                Description = tool.Description,
                File = string.IsNullOrWhiteSpace(assemblyFile) ? null : assemblyFile,
                Platforms = tool.Platforms is { Count: > 0 } ? tool.Platforms : null,
                AppIds = tool.AppIds is { Count: > 0 } ? tool.AppIds : null,
                Parameters = tool.ParametersSchema,
            });
        }

        return new PluginManifestDocument
        {
            Id = metadata.Id,
            PluginId = guid,
            Name = metadata.Name,
            Version = metadata.Version,
            Description = metadata.Description,
            Icon = metadata.Icon,
            Author = metadata.Author,
            Platforms = metadata.Platforms,
            AppIds = metadata.AppIds,
            Dependencies = metadata.Dependencies,
            Config = metadata.Config,
            Tools = entries,
            Skills = metadata.Skills,
        };
    }
}
