using Kiriyama.Agent.NativeToolSdk;

namespace Kiriyama.Agent.FsNative;

/// <summary>
/// 桌面端的原生文件系统工具集：清单是 <c>runtime: native</c>，工具由宿主在自己的
/// .NET 进程里执行，不经过 WebView，所以能直接拿到 <see cref="System.IO"/>。
///
/// 它是 <c>@agent/fs-node</c> 的对位实现——同一组工具名、同一套入参、同样的返回文案，
/// 换的只是执行引擎：那边跑在 Electron 主进程的 node:fs 上，这边跑在桌面壳的 .NET 上。
/// 对一个只想「读一下项目里的文件」的模型来说，两边看到的东西必须一模一样。
///
/// 这个类只负责装配。工具按行为拆在四个 partial 文件里（列目录 / 读写 / 编辑 / 删除），
/// 元数据在 <see cref="FsNativeMetadata"/>：一个 200 行的插件类最难读的地方就是
/// 「它到底声明了什么」和「它到底做了什么」混在一起。
/// </summary>
public sealed partial class FsNativePlugin : NativeToolPlugin
{
    public override NativePluginMetadata Metadata => FsNativeMetadata.Value;

    /// <summary>
    /// 工具按名字排序，而不是按反射给出的顺序。
    ///
    /// 反射顺序取决于方法在元数据里的排列，换 SDK 版本或重排编译单元就可能变；
    /// 而清单是要进版本库、要给人 review 的文件——顺序抖一次，diff 里就是六段无关改动。
    /// </summary>
    protected override IReadOnlyList<INativeTool> DiscoverTools() =>
        [.. base.DiscoverTools().OrderBy(tool => tool.Name, StringComparer.Ordinal)];
}
