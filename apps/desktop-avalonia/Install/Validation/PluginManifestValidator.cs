using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using FluentValidation;

namespace Kiriyama.AgentDesktop.Install.Validation;

/// <summary>工具插件清单里参与校验的部分。</summary>
public sealed class PluginManifestView
{
    public string? Id { get; init; }

    public string? Name { get; init; }

    public string? Version { get; init; }

    public string? Runtime { get; init; }

    public List<PluginToolView> Tools { get; init; } = [];

    public List<PluginSkillView> Skills { get; init; } = [];

    public static PluginManifestView From(JsonNode manifest) => new()
    {
        Id = Text(manifest, "id"),
        Name = Text(manifest, "name"),
        Version = Text(manifest, "version"),
        Runtime = Text(manifest, "runtime"),
        Tools = ReadTools(manifest),
        Skills = ReadSkills(manifest),
    };

    private static string? Text(JsonNode manifest, string property)
    {
        var node = manifest[property];
        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static List<PluginToolView> ReadTools(JsonNode manifest)
    {
        var result = new List<PluginToolView>();
        if (manifest["tools"] is not JsonArray array) return result;

        foreach (var item in array)
        {
            if (item is null) continue;

            var file = item["file"];
            result.Add(new PluginToolView(
                Name: item["name"]?.GetValue<string>(),
                Description: item["description"]?.GetValue<string>(),
                File: file is JsonValue value && value.TryGetValue<string>(out var text) ? text : null,
                HasParametersObject: item["parameters"] is JsonObject));
        }

        return result;
    }

    private static List<PluginSkillView> ReadSkills(JsonNode manifest)
    {
        var result = new List<PluginSkillView>();
        if (manifest["skills"] is not JsonArray array) return result;

        foreach (var item in array)
        {
            if (item is null) continue;

            var file = item["file"];
            result.Add(new PluginSkillView(
                Name: item["name"]?.GetValue<string>(),
                Mode: item["mode"]?.GetValue<string>(),
                File: file is JsonValue value && value.TryGetValue<string>(out var text) ? text : null));
        }

        return result;
    }
}

public sealed record PluginToolView(string? Name, string? Description, string? File, bool HasParametersObject);

public sealed record PluginSkillView(string? Name, string? Mode, string? File);

/// <summary>
/// 工具插件清单规则。
///
/// 比微应用宽松的地方：<c>tools</c> 与 <c>skills</c> 允许为空（纯配置型插件存在），
/// 严格的地方：<c>runtime</c> 只认两个值——宿主对它的处理方式完全不同，
/// 多一个拼错的值就等于装了一个永远跑不起来的插件。
/// </summary>
public sealed class PluginManifestValidator : AbstractValidator<PluginManifestView>
{
    private static readonly string[] Runtimes = ["native", "browser"];

    private static readonly string[] SkillModes = ["on-demand", "always"];

    public PluginManifestValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("id 不能为空")
            .MaximumLength(64).WithMessage("id 最长 64 个字符")
            .Matches("^[a-z0-9][a-z0-9._-]*$")
            .WithMessage("id 只能由小写字母、数字、点、下划线和短横线组成");

        RuleFor(x => x.Name).NotEmpty().WithMessage("name 不能为空");

        RuleFor(x => x.Version)
            .NotEmpty().WithMessage("version 不能为空")
            .Matches(@"^\d+\.\d+\.\d+")
            .WithMessage("version 必须是 semver（如 1.2.0）");

        RuleFor(x => x.Runtime)
            .NotEmpty().WithMessage("runtime 不能为空")
            .Must(value => Runtimes.Contains(value))
            .WithMessage("runtime 只能是 native 或 browser");

        RuleForEach(x => x.Tools).ChildRules(tool =>
        {
            tool.RuleFor(t => t.Name).NotEmpty().WithMessage("tools[].name 不能为空");
            tool.RuleFor(t => t.Description).NotEmpty().WithMessage("tools[].description 不能为空");
            tool.RuleFor(t => t.HasParametersObject)
                .Equal(true).WithMessage("tools[].parameters 必须是 JSON 对象（没有参数就写 {}）");
            tool.RuleFor(t => t.File)
                .Must(BeRelativePath).WithMessage("tools[].file 必须是包内相对路径");
        });

        RuleForEach(x => x.Skills).ChildRules(skill =>
        {
            skill.RuleFor(s => s.Name).NotEmpty().WithMessage("skills[].name 不能为空");
            skill.RuleFor(s => s.Mode)
                .Must(value => SkillModes.Contains(value))
                .WithMessage("skills[].mode 只能是 on-demand 或 always");
            skill.RuleFor(s => s.File)
                .Must(BeRelativePath).WithMessage("skills[].file 必须是包内相对路径");
        });
    }

    private static bool BeRelativePath(string? path)
    {
        // file 可以缺省：native 工具可能把实现内联在清单里，或者由宿主注册同名工具
        if (path is null) return true;
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path.StartsWith('/') || path.StartsWith('\\')) return false;

        return !path.Contains("..");
    }
}
