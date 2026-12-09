# Agent Desktop（Avalonia 宿主）

桌面外壳：一个无样式窗口 + 一个 WebView，界面全部来自 `apps/host-app` 的构建产物。
C# 侧不写业务 UI，只负责「窗口」「磁盘」「进程」「安装」这四类渲染进程做不到的事。

## 启动

```bash
pnpm dev:desktop        # 构建前端产物 → 同步 wwwroot → 启动外壳
pnpm build:desktop      # 只构建并同步产物，不启动
```

外壳加载的是**已构建的静态产物**，不是 dev server。`wwwroot` 由脚本从
`apps/host-app/dist` 与 `apps/remote-Tools/dist` 拼出来，运行时由
`Host/StaticServer.cs` 以 `http://127.0.0.1:<随机端口>` 提供——
WebKit 对 `file://` 下的跨源模块导入一律按 CORS 拒绝，`remoteEntry.js` 根本取不到。

## 目录职责

```text
Program.cs / App.axaml.cs      启动与容器装配；窗口从容器里取
Composition/                   组合根：ServiceRegistration（谁依赖谁）+ HostServices（窗口需要的服务聚合）
Shell/                         窗口外观与窗口行为
  WindowHost.cs                  窗口状态的唯一入口（UI 与桥都调它）
Style/                         原生 chrome（与 WebView 上下分区，不重叠）
  TitleBar.axaml(.cs)            顶栏：产品图标、标题、三键、拖动、双击最大化
  WindowGrips.axaml(.cs)         无边框窗口的边缘缩放热区（5px，随窗口状态显隐）
  ThemePalette.cs                前端上报的 MD3 颜色 → 原生画刷
  HostStyles.axaml               三键样式（悬停色走 DynamicResource，跟随主题）
Resources/app-icon.png         窗口图标 + 顶栏产品标记（沿用旧 desktop 应用的图标）
Host/                          基础设施
  AppPaths.cs                    数据目录（apps/ plugins/ state/ staging/ app-data/）
  StaticServer.cs                本地静态服务 + /remotes/<id>/ 的 Overlay 路由
  WebRoot.cs                     wwwroot 定位（环境变量覆盖 → 程序目录）
  WindowBridge.cs                窗口 ↔ 服务之间的延迟绑定通道
  FileSystemHost.cs              渲染进程可见的文件系统（含符号链接越界检查）
  ProjectStore.cs / SettingsStore.cs
  ShellHost.cs                   本机命令执行（超时与输出截断由宿主裁决）
Install/                       安装领域
  PackageReader.cs               目录 / zip → 暂存区；zip-slip 校验
  RemoteAppInstaller.cs          微应用：多版本目录、原子安装、回滚、卸载
  PluginInstaller.cs             工具插件：覆盖安装、保留用户配置、skill 读取
  AppPrivateStorage.cs           微应用私有数据（app-data/<id>/）
  PackageDownloader.cs           OTA 下载：限协议 / 限体积 / 强制 SHA-256
  InstallStateStore.cs           账本读写（原子写 + 串行化）
  Validation/                    FluentValidation 规则（清单契约）
Permissions/                   权限模型
  PermissionKind.cs              五种受控能力与它们的字符串 tag
  PermissionService.cs           声明制 + 逐次确认 + 拒绝即终态
  PermissionStore.cs             账本（state/permissions.json）
  DialogPermissionPrompt.cs      原生确认框（无边框卡片）
Bridge/                        渲染进程 ↔ 宿主的唯一通道
  BridgeServer.cs                JSON-RPC 分派入口
  BridgeJson.cs                  序列化约定（唯一一份）
  Handlers/                      按领域拆分的分派单元
    WindowBridgeHandler.cs         window.* / host.resolveLocalPath
    RemoteAppBridgeHandler.cs      remoteApps.*（安装、启停、私有存储、外链）
    PluginBridgeHandler.cs         plugins.*
    PermissionBridgeHandler.cs     permissions.*（设置页专用）
```

## 三条设计约束

**1. 安装是原子的。** 包先解到 `staging/`，校验通过才 `Directory.Move` 到正式目录。
任何一步失败，正式目录都没被碰过——不会出现「装了一半、侧栏里有个点进去白屏的入口」。

**2. 权限是声明的，不是默认的。** 微应用必须在 `app.manifest.json` 里列出
`permissions`，宿主才可能向用户询问；没声明就直接拒绝。用户的每个选择都写进
`state/permissions.json`，跨会话有效。卸载应用会连授权一起清掉。

**3. 路径一律由宿主拼。** 前端只提供相对路径，宿主折算成绝对路径后验证前缀。
zip 条目、私有存储路径、插件脚本路径三处都走同一套判断——这类检查漏一处就等于没有。

## 无边框窗口：外观在前端，手感在宿主

窗口是 `WindowDecorations="None"`，里面除了 WebView 什么都没有。标题栏、三个窗口
按钮、整个外观都在 `apps/host-app` 的 `TitleBar.vue` 里，按钮点击走桥
（`window.minimize` / `window.toggleMaximize` / `window.close`）。宿主不画任何 UI。

拖动和边缘缩放没法交给前端，两条硬约束卡着：

- WebKitGTK 不认 `-webkit-app-region: drag`——那是 Electron 自己实现的属性；
- Wayland 下 compositor 不允许客户端自行定位窗口，写 `Window.Position` 是空操作。

而 `BeginMoveDrag` / `BeginResizeDrag` 都要求一个 `PointerPressedEventArgs`，只能由
原生层收到那一次按下。所以 `Shell/WindowChrome.cs` 在 WebView 上方铺两层**完全透明**
的命中区（视觉上不存在）：一条盖住标题栏的拖动区、八条边缘缩放区。

热区的位置不是宿主猜的常量：`TitleBar.vue` 把 `clientHeight` 和按钮占位宽度量出来，
经 `window.setChrome` 报上来。前端换布局、改字号，热区跟着走。

## 已知缺口

- `plugins.invokeTool`：native 工具的执行宿主（AssemblyLoadContext 装载插件程序集 + 超时 + 结果协议）
  尚未接入。作者侧契约已由 `apps/packages/native-tool-sdk`（NuGet）钉死，
  宿主按同一份清单加载即可；`browser` 插件可以走 `readScript` 由渲染进程加载。
- `remoteApps.checkUpdates`：OTA 注册表协议未定，当前返回空清单。
- `design.*`：设计工具的本地文件读写仍返回 `not_implemented`。
- 无边框窗口没有系统阴影与圆角（`WindowDecorations.None` 的代价），要不要自绘由视觉决定。
