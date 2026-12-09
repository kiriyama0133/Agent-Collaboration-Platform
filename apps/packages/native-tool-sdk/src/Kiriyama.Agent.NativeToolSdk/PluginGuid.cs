using System.Security.Cryptography;
using System.Text;

namespace Kiriyama.Agent.NativeToolSdk;

/// <summary>
/// 确定性插件 GUID：RFC 4122 UUIDv5，命名空间常量 + <c>「id@version」</c>。
///
/// 这段实现必须和 <c>apps/packages/tool-sdk/src/guid.ts</c> 逐字节一致——
/// 同一个插件用 npm 打包还是用 NuGet SDK 打包，产出的 GUID 必须相同，
/// 否则下游插件的 <c>dependencies[].guid</c> 会在换打包方式后突然失效。
/// </summary>
public static class PluginGuid
{
    /// <summary>命名空间字节：ASCII 的 <c>kiriyama-plugins</c>（与 TS 侧同一个常量）。</summary>
    private static readonly byte[] Namespace =
        Encoding.ASCII.GetBytes("kiriyama-plugins");

    public static string For(string id, string version)
    {
        var name = Encoding.UTF8.GetBytes($"{id.Trim()}@{version.Trim()}");

        var input = new byte[Namespace.Length + name.Length];
        Namespace.CopyTo(input, 0);
        name.CopyTo(input, Namespace.Length);

        var digest = SHA1.HashData(input).AsSpan(0, 16);

        // RFC 4122：版本位 0101，变体位 10xx
        digest[6] = (byte)((digest[6] & 0x0F) | 0x50);
        digest[8] = (byte)((digest[8] & 0x3F) | 0x80);

        var hex = Convert.ToHexStringLower(digest);
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }
}
