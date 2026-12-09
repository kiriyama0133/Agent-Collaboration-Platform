using System.Text.RegularExpressions;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 打包前的自检。规则与宿主 <c>PluginManifestValidator</c> 对齐——
/// 同样的错误在 <c>dotnet pack</c> 时就该报出来，而不是等用户安装时才弹一句
/// 「runtime 只能是 native 或 browser」。
/// </summary>
public static partial class NativePluginValidator
{
    private static readonly string[] AllowedPlatforms = [PluginPlatforms.Desktop, PluginPlatforms.Browser];

    private static readonly string[] AllowedConfigTypes = ["string", "number", "boolean", "secret"];

    private static readonly string[] AllowedSkillModes = [SkillModes.OnDemand, SkillModes.Always];

    /// <summary>返回全部问题；空列表表示通过。</summary>
    public static IReadOnlyList<string> Validate(NativePluginMetadata metadata, IReadOnlyList<INativeTool> tools)
    {
        var errors = new List<string>();

        if (!PluginIdPattern().IsMatch(metadata.Id) || metadata.Id.Length > 64)
        {
            errors.Add("id 只能由小写字母、数字、点、下划线和短横线组成，且不超过 64 个字符。");
        }

        if (string.IsNullOrWhiteSpace(metadata.Name)) errors.Add("name 不能为空。");

        if (!SemverPattern().IsMatch(metadata.Version))
        {
            errors.Add($"version 必须是 semver（如 1.2.0），当前是「{metadata.Version}」。");
        }

        if (string.IsNullOrWhiteSpace(metadata.Description)) errors.Add("description 不能为空。");

        if (metadata.Platforms.Count == 0)
        {
            errors.Add("platforms 不能为空。");
        }
        else if (!metadata.Platforms.Contains(PluginPlatforms.Desktop))
        {
            // 这个 SDK 产出的插件由宿主原生执行，只能在桌面壳里跑。
            // 声明了 browser 却用原生实现，等于装上去永远不生效。
            errors.Add("原生插件必须声明 platforms 包含 desktop。");
        }

        foreach (var platform in metadata.Platforms.Where(p => !AllowedPlatforms.Contains(p)))
        {
            errors.Add($"未知平台「{platform}」，只能是 desktop 或 browser。");
        }

        if (tools.Count == 0)
        {
            errors.Add("插件至少需要一个工具。");
        }

        foreach (var duplicate in tools.GroupBy(t => t.Name, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            errors.Add($"工具名重复：{duplicate.Key}");
        }

        foreach (var tool in tools)
        {
            if (string.IsNullOrWhiteSpace(tool.Name)) errors.Add("tools[].name 不能为空。");
            if (string.IsNullOrWhiteSpace(tool.Description)) errors.Add($"工具「{tool.Name}」缺少 description。");

            if (tool.ParametersSchema is not System.Text.Json.Nodes.JsonObject)
            {
                // 宿主校验的是「parameters 必须是 JSON 对象」，这里是同一个约束的前置检查
                errors.Add($"工具「{tool.Name}」的 parameters 必须是 JSON 对象（无参数就写 {{}}）。");
            }
        }

        foreach (var field in metadata.Config)
        {
            if (string.IsNullOrWhiteSpace(field.Key)) errors.Add("config[].key 不能为空。");
            if (string.IsNullOrWhiteSpace(field.Label)) errors.Add($"配置项「{field.Key}」缺少 label。");
            if (!AllowedConfigTypes.Contains(field.Type))
            {
                errors.Add($"配置项「{field.Key}」的 type 非法：{field.Type}");
            }
        }

        foreach (var dependency in metadata.Dependencies)
        {
            if (string.IsNullOrWhiteSpace(dependency.Id)) errors.Add("dependencies[].id 不能为空。");
        }

        foreach (var skill in metadata.Skills)
        {
            if (string.IsNullOrWhiteSpace(skill.Name)) errors.Add("skills[].name 不能为空。");
            if (string.IsNullOrWhiteSpace(skill.Description)) errors.Add($"Skill「{skill.Name}」缺少 description。");
            if (!AllowedSkillModes.Contains(skill.Mode))
            {
                errors.Add($"Skill「{skill.Name}」的 mode 非法：{skill.Mode}");
            }

            if (string.IsNullOrWhiteSpace(skill.File) && string.IsNullOrWhiteSpace(skill.Content))
            {
                errors.Add($"Skill「{skill.Name}」必须提供 file 或 content 之一。");
            }
        }

        return errors;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$")]
    private static partial Regex PluginIdPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+")]
    private static partial Regex SemverPattern();
}
