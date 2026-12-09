using Kiriyama.Agent.FsNative;
using Kiriyama.Agent.NativeToolSdk;

// 把插件编译产物整理成宿主可直接安装的目录：
//
//   .dist/fs-native/
//   ├── manifest.json          # tools[].file 指向 lib/Kiriyama.Agent.FsNative.dll
//   ├── icon.svg               # 清单里 icon 字段指的文件
//   └── lib/                   # 插件程序集 + 它运行时真正需要的依赖
//
// 为什么是「目录」而不是 zip：宿主 PluginInstaller 两种都吃，但开发期拖一个目录进窗口，
// 改一行代码重编一次就能立刻试，不用每次压包解包。要发布时把这个目录压成 zip 即可。
//
// 用法：
//   dotnet run --project tools/Kiriyama.Agent.FsNative.Pack -- <输出目录>
// 不传输出目录时写到可执行文件旁边的 dist/（危险，仅供调试）；
// 正常路径由 csproj 的 PackPluginFolder 目标在 Build 之后调用。

const string AssemblyFileName = "Kiriyama.Agent.FsNative.dll";
const string PackAssemblyName = "Kiriyama.Agent.FsNative.Pack";
const string AssemblyEntry = $"lib/{AssemblyFileName}";
const string IconEntry = "icon.svg";

var output = Path.GetFullPath(
    args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "dist"));
var source = AppContext.BaseDirectory;

var plugin = new FsNativePlugin();

// 先自检再落盘：规则和宿主 PluginManifestValidator 一致，
// 早点在这里报错，比装到一半被宿主拒掉好查得多
var errors = NativePluginValidator.Validate(plugin.Metadata, plugin.Tools);
if (errors.Count > 0)
{
    Console.Error.WriteLine("插件未通过自检，未生成目录：");
    foreach (var error in errors) Console.Error.WriteLine($"  - {error}");
    return 1;
}

// 全量重建：上一次编译留下的旧 dll 会被宿主一起加载，而清单里没有它的任何记录，
// 「装了新版却跑着旧实现」这种问题从文件上看不出来
if (Directory.Exists(output))
{
    Directory.Delete(output, recursive: true);
}

var lib = Path.Combine(output, "lib");
Directory.CreateDirectory(lib);

var copied = new List<string>();

foreach (var file in Directory.GetFiles(source))
{
    var name = Path.GetFileName(file);
    var extension = Path.GetExtension(name);

    if (extension is not (".dll" or ".pdb")) continue;

    // 打包器自己不是插件的一部分：把 Pack.dll 塞进 lib/ 只会让宿主多加载一个 exe
    if (name.StartsWith(PackAssemblyName, StringComparison.Ordinal)) continue;

    File.Copy(file, Path.Combine(lib, name), overwrite: true);
    copied.Add($"lib/{name}");
}

if (!File.Exists(Path.Combine(lib, AssemblyFileName)))
{
    Console.Error.WriteLine($"找不到插件程序集：{AssemblyFileName}（先 dotnet build 插件工程）");
    return 1;
}

var iconSource = Path.Combine(source, "assets", IconEntry);
if (!File.Exists(iconSource))
{
    Console.Error.WriteLine($"找不到图标：{iconSource}");
    return 1;
}

File.Copy(iconSource, Path.Combine(output, IconEntry), overwrite: true);

// 清单最后写：此时文件已经就位，宿主「清单里声明的文件必须存在」这条校验才成立
var manifestPath = await NativePluginPackager
    .WriteManifestAsync(plugin, AssemblyEntry, output)
    .ConfigureAwait(false);

Console.WriteLine($"{plugin.Metadata.Id}@{plugin.Metadata.Version}  →  {output}");
Console.WriteLine($"  manifest.json   {new FileInfo(manifestPath).Length} bytes");
Console.WriteLine($"  {IconEntry}");
foreach (var entry in copied) Console.WriteLine($"  {entry}");

Console.WriteLine($"  工具 {plugin.Tools.Count} 个：{string.Join(", ", plugin.Tools.Select(tool => tool.Name))}");

return 0;
