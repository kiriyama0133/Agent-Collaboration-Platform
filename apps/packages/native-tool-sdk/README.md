# Kiriyama.Agent.NativeToolSdk

编写**原生工具插件**的 .NET SDK。原生（`runtime: native`）指工具由桌面宿主在自己的进程里执行——
也就是 Avalonia 壳里的 .NET 运行时，而不是 WebView 页面。

平台上有两套工具 SDK，边界只有一条：

| SDK | 包 | 执行位置 | 能碰什么 |
|---|---|---|---|
| `@agent/tool-sdk` | npm | WebView / 浏览器 | DOM、页面可见能力、OPFS（WebKitGTK 下不可用） |
| **本包** | NuGet | 宿主 .NET 进程 | 文件系统、进程、系统 API、MAF |

两者产出的 `manifest.json`、工具结果、JSON Schema 是同一种形状，宿主只有一条渲染与调用路径。

## 快速开始

```bash
dotnet add package Kiriyama.Agent.NativeToolSdk
```

### 特性式：声明一个插件类

```csharp
using System.ComponentModel;
using Kiriyama.Agent.NativeToolSdk;

public sealed record ReadTextArgs
{
    /// <summary>相对工作区的路径。</summary>
    [Description("Relative workspace path, e.g. \"README.md\".")]
    public required string Path { get; init; }

    [Description("Read limit in bytes. Reads the whole file when omitted.")]
    public int? MaxBytes { get; init; }
}

public sealed class FileTools : NativeToolPlugin
{
    public override NativePluginMetadata Metadata => new()
    {
        Id = "com.kiriyama.files",
        Name = "文件工具",
        Version = "1.0.0",
        Description = "按工作区读写文本文件。",
        Config =
        [
            new PluginConfigField { Key = "maxBytes", Label = "读取上限", Type = "number", DefaultValue = 65536 },
        ],
        Skills =
        [
            new NativeSkill
            {
                Name = "workspace-safety",
                Description = "写文件之前先读。",
                Mode = SkillModes.Always,
                Content = "# 规则\n- 路径相对工作区解析，`..` 一律拒绝。",
            },
        ],
    };

    [AgentTool("read_text", "读取工作区里的文本文件。")]
    public async Task<AgentToolResult> ReadAsync(
        ReadTextArgs args, AgentToolContext context, CancellationToken cancellationToken)
    {
        var path = Path.Combine(context.WorkspaceDir!, args.Path);
        return AgentToolResult.Text(await File.ReadAllTextAsync(path, cancellationToken));
    }
}
```

方法签名只有这几种合法形态，装配时校验，不合规直接抛错：

```
AgentToolResult        / Task<AgentToolResult> / ValueTask<AgentToolResult>
string                 / Task<string>
void                   / Task
```

第一个参数永远是强类型参数对象（可以省略，表示无参工具）；其后只允许
`AgentToolContext`、`CancellationToken`，顺序固定。

### 委托式：工具在运行时拼出来

```csharp
var plugin = NativePluginBuilder
    .Create("com.kiriyama.echo", "回声", "1.0.0", "演示委托式工具。")
    .Tool<EchoArgs>("echo", "原样返回 text。", args => Task.FromResult(AgentToolResult.Text(args.Text)))
    .Tool<NoArguments>("now", "返回当前时间。", (_, _, _) => Task.FromResult(AgentToolResult.Text(DateTimeOffset.UtcNow.ToString("O"))))
    .Build();
```

适合「按配置/OpenAPI 描述批量生成工具」这类场景；没有反射开销。

## 关键契约

**JSON Schema 由参数类型导出。** 用 BCL 的 `JsonSchemaExporter`，与反序列化共用一套
`System.Text.Json` 元数据——不会出现「Schema 说 string、绑定按 int 读」的错位。
`required` 来自 C# 的 `required` / 位置参数，模型看到的必填项与运行时校验是同一份。

导出后 SDK 还补两件事，`JsonSchemaExporter` 本身不做：

- **参数说明**：`[Description("...")]` 的文字落进 Schema 的 `description`。不补的话
  模型只能靠字段名猜语义，`path` 与 `base` 在它眼里没有区别。
- **可空收敛**：`int?` 会被导出成 `type: ["integer","null"]`，而「可选」在函数调用里本就由
  「不在 `required` 里」表达。多一个 `null` 分支，严格模式的端点会直接拒掉整个函数声明。

**参数校验在工具侧。** `ToolArguments` 先按 Schema 的 `required` 检查，再反序列化；
失败抛 `AgentToolException`，消息是「缺少必填参数：path」这种人话，不是 `Path: $.limit`。
宿主会把这类异常转成一条工具结果，模型能据此自我纠正。

**GUID 是确定性的。** 缺省按 `id@version` 生成 UUIDv5，算法与 npm 侧 `generatePluginGuid`
逐字节一致（已实测同值）。重打包不会让下游 `dependencies[].guid` 失效。

**结果形状与 npm 侧一致。** `content` / `change` / `images`，外加 `isError`。

## 接入 Microsoft Agent Framework

MAF 只认 `AIFunction`，适配层只有一层壳：

```csharp
var context = new AgentToolContext { WorkspaceDir = "/path/to/project", Logger = logger };
var functions = plugin.AsAIFunctions(context);   // IReadOnlyList<AIFunction>

var result = await functions[0].InvokeAsync(new AIFunctionArguments { ["path"] = "a.txt" });
```

重试、超时、权限、审计都属于宿主，不属于适配层——否则同一个插件在
「被 MAF 调用」与「被宿主直接调用」时行为会不一致。

## 上下文里有什么

| 成员 | 说明 |
|---|---|
| `Logger` | 宿主日志。插件不要用 `Console`：桌面壳的 stdout 是壳自己的诊断通道。 |
| `Config` | 用户在设置面板填的原始 JSON，配 `String/Number/Bool` 取值。 |
| `WorkspaceDir` | 当前激活项目的工作区绝对路径。 |
| `PluginDirectory` | 插件安装目录。用 `PluginFile("skills/x.md")` 拼路径，越界会被拒。 |
| `Services` | 宿主放行的服务（可选），没注入时必须降级。 |

原生插件与宿主同进程、同权限，**安全边界只有作者自己写的那几行路径检查**。
SDK 提供的只有 `PluginFile` 的越界拒绝，业务路径（工作区、用户目录）必须自己按
realpath 前缀校验。

## 打包

```csharp
var result = await NativePluginPackager.PackAsync(plugin, new NativePackageOptions
{
    AssemblyPath = "bin/Release/net10.0/Contoso.Tools.dll",
    OutputDirectory = "artifacts",
    Files =
    [
        new NativePackageFile("assets/icon.png", "assets/icon.png"),
        new NativePackageFile("skills/release/SKILL.md", "skills/release/SKILL.md"),
    ],
});
```

产出 `{id}-{version}.zip`：

```
manifest.json
lib/Contoso.Tools.dll
lib/Contoso.Tools.pdb
assets/icon.png        (如果有)
skills/...             (如果有)
```

- `tools[].file` 指向**程序集**（`lib/*.dll`），因为一个 .NET 插件的全部工具都在同一个程序集里；
  宿主按它定位程序集，再按工具名找入口。
- 打包前跑 `NativePluginValidator`，规则与宿主 `PluginManifestValidator` 对齐：
  同样的错误在 `dotnet pack` 阶段报，而不是装到一半被拒。
- 包内同名条目直接拒绝——解包时互相覆盖，事后无法复现到底是哪一份生效。

只想产出目录、让 CI 压缩的话，用 `NativePluginPackager.WriteManifestAsync`。

## 自检

`samples/Contoso.Tools.Dev` 是一个能直接跑的端到端脚本（装配 → 清单 → 参数校验 →
执行 → AIFunction → 打包），改 SDK 之后先跑它：

```bash
cd samples/Contoso.Tools.Dev
dotnet run
```

`samples/Contoso.Tools` 是示例插件本体，也是「插件工程该长什么样」的样板。

真正的参考实现是 `apps/packages/fs-native`：它在 `fs-node` 的对位位置上（同一组工具、
同一套入参、同一套返回文案），并把「编译完直接产出可安装目录」这条链路走通了——
`dotnet build` 之后就是 `.dist/fs-native/{manifest.json, icon.svg, lib/*.dll}`。

## 现状

- 宿主侧的工具执行（AssemblyLoadContext 加载、`plugins.invokeTool` 桥接）尚未接入；
  当前 `plugins.invokeTool` 返回 `not_implemented`。
- 本包先把作者侧契约钉死：清单、Schema、结果、打包。宿主加载器按同一份契约实现即可。
  插件目录里的 `lib/` 已经带齐运行时依赖（SDK 自身也在里面），加载器只需要按
  `tools[].file` 定位程序集、用插件目录做依赖解析根。
