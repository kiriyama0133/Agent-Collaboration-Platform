# 已弃用：Electron 外壳

`apps/desktop` 不再承担宿主职责，`pnpm dev:desktop` 也不再指向它。

宿主已由 **`apps/desktop-avalonia`** 接管：

| 原职责（Electron） | 现承接方（Avalonia） |
|---|---|
| `main/file-system.ts` + `@agent/fs-node` | `Host/FileSystemHost.cs`（`System.IO`，含符号链接越界检查） |
| `main/projects.ts` + SQLite | `Host/ProjectStore.cs`（JSON 清单，目录选择走 Avalonia `StorageProvider`） |
| `main/settings.ts` + SQLite | `Host/SettingsStore.cs`（JSON；只持久化，默认值仍归 schema） |
| `main/shell` + `child_process` | `Host/ShellHost.cs`（`Process`，超时与输出截断由宿主裁决） |
| preload 的 `window.agentBridge` | `apps/host-app/public/host-bridge.js`（同一形状，走一条 JSON-RPC 通道） |
| `main/window.ts`（无边框窗口控制） | `MainWindow.axaml` + 桥的 `window.*` 方法 |
| `main/plugins.ts`（Node 插件执行） | `Install/PluginInstaller.cs`（安装/启停/配置/skill 读取；`invokeTool` 的执行宿主待接入） |
| `main/remoteApps.ts`（微应用安装器） | `Install/RemoteAppInstaller.cs`（多版本目录、回滚、卸载）+ `Host/StaticServer.cs` 的 Overlay 路由 |
| `main/web-server.ts`（本地静态服务） | `Host/StaticServer.cs`（`HttpListener`，含 zip-slip 无关的路径校验与 SPA 回落） |
| 权限声明（renderer 侧自行判断） | `Permissions/PermissionService.cs`（声明 + 逐次确认 + 账本持久化） |

## 为什么还留着这个目录

不是备用方案，是迁移参考。`plugins.ts` 与 `remoteApps.ts` 里关于落盘、多版本共存、
路径校验的判断仍然有效，等 NuGet 插件通道与 Avalonia 安装器落地时可以直接对照。

## 仍可单独运行

```bash
pnpm --filter desktop dev
```

旧的 Electron 壳还能起，只是已经不在任何默认链路里。`window.agentBridge` 的形状两边一致，
所以前端代码不需要为「跑在哪个壳上」分叉。

## 启动新外壳

```bash
pnpm dev:desktop         # 构建前端产物 → 同步 wwwroot → 启动 Avalonia 外壳
pnpm build:desktop       # 只构建并同步产物，不启动
```

外壳加载的是**已经 build 完的静态产物**，不是 dev server：`pnpm dev:desktop` 内部先跑
两次 `vite build --mode desktop`，把 `host-app/dist` 与 `remote-Tools/dist` 铺进
`apps/desktop-avalonia/wwwroot`，再由外壳起一个本地静态服务（`http://127.0.0.1:<随机端口>`）提供给 WebView。

所以不存在「等编译」「白屏重载」那套时序问题，代价是改完前端要重跑一次命令。
边改边看用 `pnpm dev:web` 在浏览器里调，调完再回来。
