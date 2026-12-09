# fs-native

桌面端的**原生**文件系统工具插件：清单里是 `runtime: native`，工具由 Avalonia 宿主在自己的
.NET 进程里执行，不经过 WebView、不经过 Electron 主进程。

它是 `apps/packages/fs-node` 的对位实现——同一组工具、同一套入参、同一套返回文案，
换的只是执行引擎：那边跑在 `node:fs` 上，这边跑在 `System.IO` 上。
对调用它的模型来说，两边看到的东西应该一模一样。

## 目录结构

```
fs-native/
├── icon.svg                                   # 随包图标，清单 icon 字段指它
├── src/Kiriyama.Agent.FsNative/               # 插件本体（类库，被宿主加载）
│   ├── FsNativePlugin.cs                      # 装配：元数据 + 排序后的工具集合
│   ├── FsNativeMetadata.cs                    # 清单元数据（id / 配置项，无前置依赖）
│   ├── Arguments/FsNativeArguments.cs         # 六个工具的强类型入参（Schema 从这里导出）
│   ├── Tools/                                 # 工具按行为拆四个 partial 文件
│   │   ├── ListingTools.cs                    #   list_dir
│   │   ├── ContentTools.cs                    #   read_file / write_file
│   │   ├── EditTools.cs                       #   edit_file
│   │   └── DirectoryTools.cs                  #   create_dir / delete_entry
│   └── Workspace/                             # 虚拟路径、忽略规则、文件操作
└── tools/
    ├── Kiriyama.Agent.FsNative.Pack/          # 编译完把产物整理成安装目录
    └── Kiriyama.Agent.FsNative.Smoke/         # 六个工具的端到端自检（能直接跑的脚本）
```

## 编译

```bash
dotnet build apps/packages/fs-native/tools/Kiriyama.Agent.FsNative.Pack/Kiriyama.Agent.FsNative.Pack.csproj
# 或者
pnpm build:fs-native
```

编译完直接产出宿主能装的目录（`Pack` 工程的 `PackPluginFolder` 目标在 `Build` 之后跑）：

```
.dist/fs-native/
├── manifest.json                       # tools[].file 指向 lib/Kiriyama.Agent.FsNative.dll
├── icon.svg
└── lib/
    ├── Kiriyama.Agent.FsNative.dll     # 插件程序集：六个工具都在里面
    ├── Kiriyama.Agent.NativeToolSdk.dll
    ├── Microsoft.Extensions.AI.Abstractions.dll
    └── Microsoft.Extensions.Logging.Abstractions.dll
```

**为什么是目录不是 zip**：宿主 `PluginInstaller` 两种都吃；开发期把目录拖进窗口就能装，
改一行重编一次即可，不用每次压包解包。发布时把这个目录压成 zip 就是分发包。

**为什么清单要在编译之后生成**：`manifest.json` 里的工具名、描述、JSON Schema、GUID
全部由 C# 类型推出来（`plugin.Manifest()`）。用 MSBuild 脚本另写一遍清单，等于把
「插件长什么样」实现两次，早晚对不上。所以产出一个 exe 去跑插件自己的代码。

## 自检

改完路径规则、判重逻辑或返回文案之后跑它——这些文案是模型侧契约的一部分，
变了之后模型的行为也会变，只是不会有人给你报错：

```bash
cd apps/packages/fs-native/tools/Kiriyama.Agent.FsNative.Smoke
dotnet run
```

它会在临时目录里造一个工作区，跑完 25 项断言（清单、Schema、六个工具、边界拒绝）。
装进宿主之前先让它绿，比在窗口里拖来拖去快得多。

## 安装

产物就是一个目录，宿主的 `PluginInstaller` 直接吃目录（也吃同内容的 zip）：

- 桌面壳里拖进窗口，或走 `plugins.install` 桥；
- 装完落在 `<appData>/plugins/com.kiriyama.fs-native/`，账本记在 `state/tool-plugins.json`，
  配置按清单里的 `config` 项合并（用户填过的值优先）。

## 工具

| 工具 | 参数 | 行为 |
|---|---|---|
| `fs_native_list_dir` | `path?`（默认 `/`） | 列直接子项，目录带 `/` 后缀；隐藏 `node_modules` / `.git` / `dist` 等 |
| `fs_native_read_file` | `path` | 读 UTF-8 文本；超过 `maxReadChars` 截断并在正文标注 |
| `fs_native_write_file` | `path`、`content` | 覆盖写；父目录必须已存在（避免一次笔误造出一串空目录） |
| `fs_native_edit_file` | `path`、`old_string`、`new_string`、`replace_all?` | 字面量替换；默认要求唯一匹配 |
| `fs_native_create_dir` | `path` | 建目录，缺失父级一并补 |
| `fs_native_delete_entry` | `path` | 删文件或整个目录（递归），删根拒绝 |

路径一律是**工作区虚拟路径**（`/src/main.cs`），不是本机绝对路径。工作区根取
`context.WorkspaceDir`，没有就用配置里的 `rootDir`；两者都没有时直接报错，
不退回当前目录——桌面壳的工作目录是安装目录，静默回退等于让模型在插件自己的安装目录里翻文件。

## 与 fs-node 的一致性

- **工具名**只差前缀（`fs_node_*` / `fs_native_*`）：两个插件能同时装，同名工具会互相覆盖。
- **入参键名**逐字对齐，包括 `old_string` / `replace_all` 这种 snake_case：同一个动作
  在两套工具里有两套拼写，模型迟早拼错一次。
- **返回文案**对齐（`N entries`、`· N lines · truncated`、`Replaced N occurrence(s)`），
  差异只在于错误信息是中文（与宿主、与 fs-node 的 `operations.ts` 同一口径）。
- **路径语义**对齐：`..` 与 `.` 一律拒绝而不是解析；写文件要求父目录存在；删根拒绝；
  删目录递归清空。

## 安全边界

原生插件与宿主同进程、同权限，安全边界只有作者自己写的那几行路径检查，这一层做了这些：

1. `..` / `.` 在归一化阶段直接拒绝，不做「解析后仍然在根内」的妥协；
2. 归一化后拒绝 `\`、`\0`（Windows 上再拒绝 `:`），避免 `a\..\b` 绕过前缀检查；
3. 落地前比对绝对路径前缀，越界即抛 `AgentToolException`；
4. 删根、写根单独拦。

**没做**的：符号链接。工作区里如果有一条指向工作区外的软链接，跟着它读写就会出界
（fs-node 同样如此）。真要封死得逐段做 realpath 比对，代价是每次调用多几次 syscall；
桌面端目前按「用户自己的项目目录」来信任，遇到需要收紧的场景再补。

## 两个容易踩的地方

`Pack` 在写盘前会跑 `NativePluginValidator`（规则与宿主 `PluginManifestValidator` 一致），
自检不过就退出非零、不产出目录——装到一半被宿主拒掉是最难查的一类失败。

工具顺序按名字排序，不顺从反射顺序：清单要进版本库、要被人 review，
顺序抖一次，diff 里就是六段无关改动。

**另一个坑**：`FsNativePlugin` 是 `partial` 类，分散在 `Tools/*.cs`。这些文件的
`namespace` 必须与 `FsNativePlugin.cs` 完全一致——`partial` 跨命名空间不会编译报错，
而是变成两个独立的类，运行时表现是「插件没有任何 `[AgentTool]` 方法」。
