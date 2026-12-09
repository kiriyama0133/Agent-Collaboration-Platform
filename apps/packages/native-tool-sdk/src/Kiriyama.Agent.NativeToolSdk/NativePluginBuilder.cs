namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 流式构建插件。
///
/// 与继承 <see cref="NativeToolPlugin"/> 相比，这条路不依赖反射、不需要为参数类型写方法，
/// 适合「工具在运行时按配置拼出来」的场景（比如把一份 OpenAPI 描述映射成若干工具）。
/// </summary>
public sealed class NativePluginBuilder
{
    private readonly string _id;
    private readonly string _name;
    private readonly string _version;
    private readonly string _description;

    private readonly List<string> _platforms = [PluginPlatforms.Desktop];
    private readonly List<string> _appIds = ["*"];
    private readonly List<PluginConfigField> _config = [];
    private readonly List<PluginDependency> _dependencies = [];
    private readonly List<NativeSkill> _skills = [];
    private readonly List<INativeTool> _tools = [];

    private string? _author;
    private string? _icon;
    private string? _guid;

    private NativePluginBuilder(string id, string name, string version, string description)
    {
        _id = id;
        _name = name;
        _version = version;
        _description = description;
    }

    public static NativePluginBuilder Create(string id, string name, string version, string description) =>
        new(id, name, version, description);

    public NativePluginBuilder Author(string author)
    {
        _author = author;
        return this;
    }

    /// <summary>包内相对路径的图标。</summary>
    public NativePluginBuilder Icon(string iconPath)
    {
        _icon = iconPath;
        return this;
    }

    /// <summary>显式指定 GUID。留空则按 <c>id@version</c> 生成（推荐，重打包不会漂移）。</summary>
    public NativePluginBuilder WithGuid(string guid)
    {
        _guid = guid;
        return this;
    }

    public NativePluginBuilder Platforms(params string[] platforms)
    {
        _platforms.Clear();
        _platforms.AddRange(platforms);
        return this;
    }

    public NativePluginBuilder AppIds(params string[] appIds)
    {
        _appIds.Clear();
        _appIds.AddRange(appIds);
        return this;
    }

    public NativePluginBuilder Config(PluginConfigField field)
    {
        _config.Add(field);
        return this;
    }

    public NativePluginBuilder Depend(PluginDependency dependency)
    {
        _dependencies.Add(dependency);
        return this;
    }

    public NativePluginBuilder Skill(NativeSkill skill)
    {
        _skills.Add(skill);
        return this;
    }

    /// <summary>登记一个工具（完整形态：拿得到上下文与取消令牌）。</summary>
    public NativePluginBuilder Tool<TArgs>(
        string name,
        string description,
        Func<TArgs, AgentToolContext, CancellationToken, Task<AgentToolResult>> execute,
        IReadOnlyList<string>? platforms = null,
        IReadOnlyList<string>? appIds = null)
        where TArgs : class
    {
        _tools.Add(new DelegateTool<TArgs>(name, description, execute, platforms, appIds));
        return this;
    }

    /// <summary>登记一个工具（只需要参数与上下文）。</summary>
    public NativePluginBuilder Tool<TArgs>(
        string name,
        string description,
        Func<TArgs, AgentToolContext, Task<AgentToolResult>> execute,
        IReadOnlyList<string>? platforms = null,
        IReadOnlyList<string>? appIds = null)
        where TArgs : class
    {
        return Tool<TArgs>(
            name,
            description,
            (args, context, _) => execute(args, context),
            platforms,
            appIds);
    }

    /// <summary>登记一个工具（纯函数形态）。</summary>
    public NativePluginBuilder Tool<TArgs>(
        string name,
        string description,
        Func<TArgs, Task<AgentToolResult>> execute,
        IReadOnlyList<string>? platforms = null,
        IReadOnlyList<string>? appIds = null)
        where TArgs : class
    {
        return Tool<TArgs>(
            name,
            description,
            (args, _, _) => execute(args),
            platforms,
            appIds);
    }

    public NativeToolPlugin Build() => new BuiltPlugin(new NativePluginMetadata
    {
        Id = _id,
        Name = _name,
        Version = _version,
        Description = _description,
        Author = _author,
        Icon = _icon,
        Guid = _guid,
        Platforms = [.. _platforms],
        AppIds = [.. _appIds],
        Config = [.. _config],
        Dependencies = [.. _dependencies],
        Skills = [.. _skills],
    }, [.. _tools]);

    private sealed class BuiltPlugin(
        NativePluginMetadata metadata,
        IReadOnlyList<INativeTool> tools) : NativeToolPlugin
    {
        public override NativePluginMetadata Metadata => metadata;

        // 工具是构建期就定好的，不需要再扫描一次
        protected override IReadOnlyList<INativeTool> DiscoverTools() => tools;
    }
}
