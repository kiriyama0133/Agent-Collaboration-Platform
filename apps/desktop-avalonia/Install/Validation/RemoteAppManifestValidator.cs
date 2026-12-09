using System.Collections.Generic;
using System.Text.Json.Nodes;
using FluentValidation;
using Kiriyama.AgentDesktop.Host;
using Kiriyama.AgentDesktop.Permissions;

namespace Kiriyama.AgentDesktop.Install.Validation;

/// <summary>
/// 安装时真正参与校验的那部分清单字段。
///
/// 刻意做成「投影」而不是把整个 manifest 反序列化成强类型：校验只关心十来个字段，
/// 其余内容（dock 控件、设置页声明、未来的扩展点）对宿主来说是**不透明**的，
/// 原样存盘、原样交给前端即可。投影让规则集中在这里，也让新增字段不需要改 C#。
/// </summary>
public sealed class RemoteAppManifestView
{
    public string? Id { get; init; }

    public string? FederationName { get; init; }

    public string? Guid { get; init; }

    public string? Name { get; init; }

    public string? Version { get; init; }

    public string? HostApiVersion { get; init; }

    public string? Entry { get; init; }

    public List<string> Platforms { get; init; } = [];

    public List<string> Permissions { get; init; } = [];

    public bool HasNavLabel { get; init; }

    public bool HasExposesApp { get; init; }

    public static RemoteAppManifestView From(JsonNode manifest) => new()
    {
        Id = Text(manifest, "id"),
        FederationName = Text(manifest, "federationName"),
        Guid = Text(manifest, "guid"),
        Name = Text(manifest, "name"),
        Version = Text(manifest, "version"),
        HostApiVersion = Text(manifest, "hostApiVersion"),
        Entry = Text(manifest, "entry"),
        Platforms = Strings(manifest, "platforms"),
        Permissions = Strings(manifest, "permissions"),
        HasNavLabel = manifest["nav"]?["label"] is not null,
        HasExposesApp = manifest["exposes"]?["app"] is not null,
    };

    private static string? Text(JsonNode manifest, string property)
    {
        var node = manifest[property];
        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static List<string> Strings(JsonNode manifest, string property)
    {
        var result = new List<string>();
        if (manifest[property] is not JsonArray array) return result;

        foreach (var item in array)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0)
            {
                result.Add(text);
            }
        }

        return result;
    }
}

/// <summary>
/// 微应用清单规则。
///
/// 每条消息都是给**打包的人**看的，不是给最终用户看的：安装失败时前端会把它们
/// 用「；」拼起来直接显示，所以必须指明是哪个字段、错在哪。
/// </summary>
public sealed class RemoteAppManifestValidator : AbstractValidator<RemoteAppManifestView>
{
    public RemoteAppManifestValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("id 不能为空")
            .MaximumLength(64).WithMessage("id 最长 64 个字符")
            .Matches("^[a-z0-9][a-z0-9._-]*$")
            .WithMessage("id 只能由小写字母、数字、点、下划线和短横线组成，且必须以字母或数字开头");

        RuleFor(x => x.FederationName)
            .NotEmpty().WithMessage("federationName 不能为空")
            .Matches("^[A-Za-z_$][A-Za-z0-9_$]*$")
            .WithMessage("federationName 必须是合法的 Module Federation 变量名");

        RuleFor(x => x.Name).NotEmpty().WithMessage("name 不能为空");

        RuleFor(x => x.Version)
            .NotEmpty().WithMessage("version 不能为空")
            .Matches(@"^\d+\.\d+\.\d+")
            .WithMessage("version 必须是 semver（如 1.2.0）");

        RuleFor(x => x.HostApiVersion)
            .NotEmpty().WithMessage("hostApiVersion 不能为空")
            .Must(value => HostApi.IsCompatible(value))
            .WithMessage($"宿主 ABI 不兼容：此包要求的 hostApiVersion 与当前宿主（{HostApi.Version}）不匹配");

        RuleFor(x => x.Platforms)
            .Must(platforms => platforms.Contains("desktop"))
            .WithMessage("platforms 必须包含 \"desktop\"，否则桌面宿主无法加载");

        RuleFor(x => x.Entry)
            .NotEmpty().WithMessage("entry 不能为空")
            .Must(BeRelativePath).WithMessage("entry 必须是包内相对路径，不能以 / 开头或包含 ..");

        RuleFor(x => x.Permissions)
            .Must(AllKnown).WithMessage("permissions 里含有宿主不认识的权限标识");

        RuleFor(x => x.HasExposesApp)
            .Equal(true).WithMessage("exposes.app 不能为空，宿主需要它来加载微应用入口");

        RuleFor(x => x.HasNavLabel)
            .Equal(true).WithMessage("nav.label 不能为空，侧栏需要一个显示名");

        RuleFor(x => x.Guid)
            .Must(value => value is null || System.Guid.TryParse(value, out _))
            .WithMessage("guid 不是合法的 UUID");
    }

    private static bool BeRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path.StartsWith('/') || path.StartsWith('\\')) return false;

        return !path.Contains("..");
    }

    private static bool AllKnown(List<string> permissions)
    {
        foreach (var tag in permissions)
        {
            if (!PermissionKinds.TryParse(tag, out _)) return false;
        }

        return true;
    }
}
