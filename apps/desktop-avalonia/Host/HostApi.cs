using System;

namespace Kiriyama.AgentDesktop.Host;

/// <summary>
/// 宿主与微应用之间的 ABI 版本。
///
/// 语义与前端 <c>@kiriyama-agent/remote-sdk</c> 的 <c>HOST_API_VERSION</c> 完全一致：
/// 微应用在 manifest 里写 <c>hostApiVersion</c>，安装时按同一套规则判定兼容性。
/// 两边必须同步改——所以这个常量在 C# 里只做「镜像」，不做独立演进。
/// </summary>
public static class HostApi
{
    public const string Version = "1.0.0";

    /// <summary>
    /// 支持 <c>*</c>、<c>^x.y.z</c>、<c>&gt;=x.y.z</c>、精确 <c>x.y.z</c>。
    /// 不认识的写法一律判为不兼容：宁可装不上，也不要装上一个行为无法预期的微应用。
    /// </summary>
    public static bool IsCompatible(string? required, string hostVersion = Version)
    {
        if (string.IsNullOrWhiteSpace(required)) return true;

        var trimmed = required.Trim();
        if (trimmed == "*") return true;

        if (!TryParseSemver(hostVersion, out var host)) return false;

        if (trimmed.StartsWith('^'))
        {
            if (!TryParseSemver(trimmed[1..], out var range)) return false;

            // caret 只锁主版本：宿主 1.x 能跑要求 ^1.y 的应用，2.0 则不行
            return host.Major == range.Major && Compare(host, range) >= 0;
        }

        if (trimmed.StartsWith(">=", StringComparison.Ordinal))
        {
            return TryParseSemver(trimmed[2..], out var range) && Compare(host, range) >= 0;
        }

        return TryParseSemver(trimmed, out var exact) && Compare(host, exact) == 0;
    }

    private readonly record struct Semver(int Major, int Minor, int Patch);

    private static bool TryParseSemver(string raw, out Semver version)
    {
        version = default;

        var trimmed = raw.Trim();
        var cut = trimmed.IndexOfAny(['-', '+']);
        if (cut >= 0) trimmed = trimmed[..cut];

        var parts = trimmed.Split('.');
        if (parts.Length < 3) return false;

        if (!int.TryParse(parts[0], out var major)
            || !int.TryParse(parts[1], out var minor)
            || !int.TryParse(parts[2], out var patch))
        {
            return false;
        }

        version = new Semver(major, minor, patch);
        return true;
    }

    private static int Compare(Semver left, Semver right)
    {
        if (left.Major != right.Major) return left.Major - right.Major;
        if (left.Minor != right.Minor) return left.Minor - right.Minor;
        return left.Patch - right.Patch;
    }
}
