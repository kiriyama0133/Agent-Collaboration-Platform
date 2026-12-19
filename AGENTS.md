# AI Agent Development Guidelines / AI Agent 开发指南

## 1. Project Overview / 项目概览
- **[EN]** Local-first AI agent workspace: an Electron 44 desktop application whose UI is a Module Federation (`@module-federation/vite`) micro-frontend. `host-app` hosts `remote-Chat`, `remote-Agent`, `remote-Design` (OpenPencil Studio), `remote-Tools`, and dynamically installed `.zip` micro-apps / plugins. There is **no backend server cluster** — each AI-enabled micro-app ships its own isolated .NET 10 Microsoft Agent Framework (`Microsoft.Agents.AI`) assembly loaded in-process via Node-API (`node-api-dotnet`), with all persistence stored in isolated local SQLite databases.
- **[CN]** 本地优先的 AI Agent 工作台：Electron 44 桌面应用，界面采用 `@module-federation/vite` 微前端架构。`host-app` 承载 `remote-Chat`、`remote-Agent`、`remote-Design`（OpenPencil Studio）、`remote-Tools` 以及动态拖拽安装的 `.zip` 微应用与插件。**没有后端服务集群**——每个具备 AI 能力的微应用各自携带独立的 .NET 10 Microsoft Agent Framework（`Microsoft.Agents.AI`）原生程序集，通过 Node-API（`node-api-dotnet`）按需加载进 Electron 主进程，全部数据落在各自隔离的本地 SQLite 数据库中。

## 2. Tech Stack / 核心技术栈
- **Shell / 桌面外壳**: Electron 44（main + preload + renderer）、`electron-vite`、`@electron-toolkit/*`、`electron-updater`、`node:sqlite` + Drizzle ORM（宿主 `agent.db`）、`node:worker_threads`（Node 插件执行沙箱）。
- **Frontend / 前端**: TypeScript monorepo（pnpm）、Vue 3.5、`@module-federation/vite`（**唯一微前端方案，严禁引入 `qiankun`**）、Tailwind CSS v4、Ark UI（`@ark-ui/vue`）、Pinia、Skia/CanvasKit（OpenPencil 画布）。
- **Native Agent Runtimes / 进程内原生运行时**: C# / .NET 10（解决方案 `Platform.slnx`）：
  - `apps/remote-Chat/native/Maf.Chat.csproj`
  - `apps/remote-Agent/native/Maf.Agent.csproj`
  - `apps/remote-Design/native/Maf.Design.csproj`
  基于 `Microsoft.Agents.AI`（`ChatClientAgent`）、`Microsoft.Agents.AI.Workflows`（`WorkflowBuilder` + `RequestPort`）、`ModelContextProtocol`（C# Native MCP 客户端）与 `Microsoft.JavaScript.NodeApi` 编译为进程内 N-API 模块。
- **SDKs / 扩展开发套件**:
  - `@kiriyama-agent/remote-sdk`：微应用清单、打包器（`kiriyama-pack-remote`）、宿主上下文、`MafClient`、`McpSettingsPanel`、后台任务状态汇报（`createRemoteTaskReporter`）及同进程能力注册表（`registerRemoteCapability` / `useCapability`）。
  - `@kiriyama-agent/plugin-tool`：工具与 UI 扩展一体化插件 SDK（`definePlugin` / `defineTool` / `uiExtensions`），打包器 `kiriyama-pack-plugin` 内置 `@vue/compiler-sfc` 支持直接编译 `.vue` 单文件组件。
- **Removed, do not reintroduce / 已移除且不得回加**: 单体 `apps/packages/maf`、旧 `@kiriyama-agent/tool-sdk`、Aspire AppHost、YARP、Keycloak、RabbitMQ、PostgreSQL、SignalR、MassTransit。

---

## 3. System Architecture / 系统架构

### 3.1 Process Topology & Privilege Isolation / 进程拓扑与权限隔离
- **Renderer (`host-app` + Federated Remotes)**:
  - **[EN]** `host-app` owns routing, merged titlebar/dock slots, `<KeepAlive>` view caching, `<RemoteBoundary>` error containment, global state (`@agent/app-state`), and `<Toaster />`. Remotes (`remote-Chat`, `remote-Agent`, `remote-Design`, `remote-Tools`, and OTA-installed remotes) mount inside the host without owning raw Electron IPC handles.
  - **[CN]** `host-app` 负责路由、合并式顶部菜单栏/Dock 插槽、`<KeepAlive>` 跨页视图保活、`<RemoteBoundary>` 异常隔离、全局状态（`@agent/app-state`）与全局 `<Toaster />`。各微应用作为联邦模块在宿主内渲染，不直接持有底层 `ipcRenderer`。
- **One-Shot Privileged Bridge Claim / 特权桥一次性认领**:
  - **[EN]** `preload/index.ts` exposes `window.agentBridge` (scoped workspace/window bridges) and a one-shot `window.__KIRIYAMA_CLAIM_HOST_BRIDGE__` (`claimOnce()`). `host-app` claims `HostPrivilegedBridge` (`invokeNative`, `store`, `invokePluginTool`, `remoteAppPrivate`) synchronously during bootstrap, locking out any dynamic micro-app from claiming raw cross-app native/SQLite channels; `host-app` then injects appId-bound capabilities via `RemoteHostContext`.
  - **[CN]** `preload/index.ts` 将跨应用敏感通道（`invokeNative`、`store`、`invokePluginTool`、`remoteAppPrivate`）收敛进一次性认领函数 `window.__KIRIYAMA_CLAIM_HOST_BRIDGE__`。`host-app` 在同步启动期一次性认领后立即锁死，杜绝第三方微应用越权伪造 `appId`；宿主再按微应用 `manifest.permissions` 绑定并发放窄接口。
- **Main Process & N-API Native Modules (`apps/desktop/src/main/nativeModules.ts`)**:
  - **[EN]** `NativeModuleHost` loads each micro-app's `.dll` lazily on first call (preferring the OTA-installed release directory, falling back to `DEV_FALLBACK_DLLS` in dev). Renderers invoke `agent:native:invoke(appId, method, payloadJson)` where `method` MUST belong to `ALLOWED_NAMESPACES = Set(['Settings', 'Conversations', 'Chat', 'Mcp', 'Diagnostics'])`. `Host.init` / `Host.release` are reserved exclusively for the main process. The main process injects `__context: { connectionId, dataDir }` (`connectionId = wc:<webContents.id>`); when a window closes, `releaseConnection` cancels active turns and cleans up client-tool registrations.
  - **[CN]** `NativeModuleHost` 按 `appId` 懒加载对应微应用的 `.dll`（优先使用已安装微应用包内的原生模块，开发态回退到 `DEV_FALLBACK_DLLS`）。渲染进程只能调用白名单命名空间 `ALLOWED_NAMESPACES`（`Settings`、`Conversations`、`Chat`、`Mcp`、`Diagnostics`），生命周期方法 `Host.init` / `Host.release` 仅供主进程调用。主进程强制注入 `__context: { connectionId, dataDir }`；窗口销毁时自动调用 `release` 终止在途对话流与挂起工具。
- **Node Plugin Worker Sandbox (`apps/desktop/src/main/pluginWorker.ts`)**:
  - **[EN]** Plugins with `runtime: 'node'` execute inside isolated `node:worker_threads` workers rather than blocking or polluting the Electron main thread.
  - **[CN]** `runtime: 'node'` 的插件工具在独立的 `node:worker_threads` 工作线程中隔离执行，避免阻塞或污染 Electron 主进程。

### 3.2 Data Access & Storage Isolation / 数据访问与存储隔离
- **Strict Per-Owner SQLite Databases / 严格的一方一库**:
  - `agent.db`（`apps/desktop/src/main/db/schema.ts`，Drizzle ORM）：仅存宿主级元数据（`projects`、`settings`、`plugins`、`remote_apps`）。**严禁**将微应用或 C# Native 模块的业务表写入宿主 `schema.ts`。
  - `<userData>/Maf.Chat/maf.db`、`<userData>/Maf.Agent/maf.db`、`<userData>/Maf.Design/maf.db`：由各自 C# 模块的 `SqliteSessionStore` / `SqliteConversationStore` 使用 `Microsoft.Data.Sqlite` 独立打开并维护 schema（含 `conversations`、`messages`、`runtime_settings` 里的 AI/Search/MCP 配置）。
  - `<userData>/stores/<appId>.db`：前端微应用通用私有 SQLite，经 `ipc.store`（`query` / `batch` / `migrate`）配合 `drizzle(createStoreProxy(useAppStore()))` 访问；保留库名（`RESERVED_STORE_IDS`）对渲染进程只返回标准拒绝信封。
  - `<userData>/openpencil-canvases/*.fig`：OpenPencil 画布原生二进制存储（`agent:design:*`）。
- **Pull-Based Native Streaming / 拉取式原生流通信**:
  - **[EN]** All AI turns run over `@kiriyama-agent/remote-sdk`'s `createMafClient(bridge)`: `Chat.start` returns a `streamId`, `Chat.next` pulls structured `ChatStreamEvent` items one by one until `null`, and `Chat.cancel` aborts the turn. Never introduce SignalR, WebSocket, or HTTP backends for local agent turns.
  - **[CN]** 所有 AI 会话统一通过 `@kiriyama-agent/remote-sdk` 的 `createMafClient(bridge)` 驱动：`Chat.start` 创建流，`Chat.next` 逐条拉取 `ChatStreamEvent` 直至 `null`，`Chat.cancel` 取消回合。禁止为本地对话回加 SignalR、WebSocket 或 HTTP 服务。

### 3.3 Microsoft Agent Framework Turn Pipeline / MAF 回合与工作流架构
- **Modular Turn Responsibilities / 单一职责拆分（严禁巨型 Runner 与管道混杂）**:
  - **[EN]** Across `Maf.Agent`, `Maf.Design`, and `Maf.Chat`, turn execution is cleanly split into small, review-friendly single-responsibility files:
    1. `*TurnRunner.cs`: Thin top-level lifecycle orchestrator only (~100 lines) — initializes turn context, emits `TurnStarted`/`TurnFinished`, dispatches to direct streaming or Plan workflow, and delegates persistence.
    2. `*TurnState.cs`: Pure thread-safe state container (zero I/O, zero event emission) — encapsulates `_answer` (`AppendAnswer`/`GetAnswer`), steps, usage, tool screenshots (`RecordToolImage`/`TryGetToolImage`), **per-iteration batch tool failure tracking** (`RecordToolOutcome(iteration, batchSize, failed, maxRounds)` without side effects), explicit `TryTripCircuitBreaker()`, and `ResetForNextPhase()` (which also clears planner screenshots).
    3. `*MessageFactory.cs`: Stateless message & multimodal `DataContent` builder.
    4. `*ChatMiddlewares.cs` / `ChatMiddlewares.cs`: Two single-responsibility `DelegatingChatClient` layers registered in `ChatClientBuilder` outer-to-inner (`FunctionInvocation` -> `ContextPreparation` -> `StreamTelemetry` -> `rawClient`):
       - `ContextPreparationMiddleware`: short-circuits on `AbortedWithError`, trims text history **first**, injects at most the newest `2` deduplicated tool screenshots within remaining token budget, and trips `context_budget_exceeded` before hitting upstream (`0` upstream calls/retries).
       - `StreamTelemetryMiddleware`: pure streaming observer for `TextReasoningContent` (`thought_start`/`thought_delta`) and `UsageContent`.
    5. `*ToolAdapters.cs`: Parallel tool adapters (`AllowConcurrentInvocation = true`), explicit circuit breaker tripping on consecutive all-failed rounds, and MCP `CallToolResult` image block extraction into multimodal `DataContent`.
    6. `*AgentFactory.cs` & `*TurnPersister.cs`: Dedicated agent/pipeline assembly (forwarding protocol-native MCP `ServerInstructions` without hardcoding any specific MCP server) and SQLite persistence + tail event emission.
    7. `AgentPlanWorkflow.cs` / `DesignPlanWorkflow.cs`: MAF `WorkflowBuilder` + `RequestPort<PlanProposalDto, PlanDecisionDto>` Human-in-the-Loop workflow with physical read-only tool isolation in the Planner node.
  - **[CN]** `Maf.Agent`、`Maf.Design` 与 `Maf.Chat` 的回合执行统一按单一职责拆分为小型可审查文件（严禁巨型 Runner 与状态/中间件副作用混杂）：
    1. `*TurnRunner.cs`（~100 行）：仅负责顶层生命周期编排（初始化、发送起止事件、分派直跑或 Plan 工作流、委托落库）。
    2. `*TurnState.cs`：纯线程安全状态容器（零 I/O、零事件写入），收口 `AppendAnswer`/`GetAnswer`、按模型轮次 `Iteration` 聚合的并发批次失败评估 `RecordToolOutcome`（纯评估不改熔断标志）、显式 `TryTripCircuitBreaker()` 及跨阶段清理 `ResetForNextPhase()`。
    3. `*MessageFactory.cs`：无状态消息与多模态 `DataContent` 组装器。
    4. `*ChatMiddlewares.cs` / `ChatMiddlewares.cs`：按 `ChatClientBuilder` 外→内顺序拆成两层独立中间件：`ContextPreparationMiddleware`（已熔断短路、先裁剪纯文本再有界/去重注入最新 2 张工具截图、超预算零上游调用直接短路）与 `StreamTelemetryMiddleware`（纯粹观测思维链与 Token 用量）。
    5. `*ToolAdapters.cs`：支持并发工具调用，仅当连续多轮整批工具全败时由调用方显式触发熔断，并自动提取 MCP `CallToolResult` 图像块直传视觉上下文。
    6. `*AgentFactory.cs` 与 `*TurnPersister.cs`：独立负责 `ChatClientAgent` 管道装配（仅透传 MCP 协议原生 `ServerInstructions`，不硬编码任何特定 MCP 提示词）与 SQLite 事务落库通知。
    7. `*PlanWorkflow.cs`：基于 MAF `WorkflowBuilder` + `RequestPort` 的 Plan 审批工作流（规划期物理屏蔽副作用工具，支持自定义补充指令 `CustomInput`）。
- **No Hardcoded Context Cap or Model Guessing / 无硬编码上下文上限与无保底模型猜测**:
  - **[EN]** Context token budgets default to **unlimited (`null` / `0`)**, deferring to the upstream model's native window unless the user explicitly enables a token cap in Settings. Saving model settings (`Settings.configureAi`) immediately updates the active runtime configuration and triggers session refresh; never guess multimodal capability by model name strings or degrade user/tool images into placeholder text.
  - **[CN]** 上下文 Token 上限默认关闭（不设死 `24000` 等硬编码限制），交由模型原生窗口决定，仅在用户于「运行约束」中主动开启时生效。模型配置保存即刻生效，严禁靠模型名字字符串猜测是否支持多模态，也严禁在代码里将图片悄悄降级为“不支持多模态”的占位文本。

### 3.4 Native MCP, Default WebMCP & Host Dev Diagnostics / 原生 MCP 与 WebMCP 体系
- **Per-Micro-App Native MCP (`McpToolManager.cs`)**:
  - **[EN]** MCP servers are managed per micro-app inside its own C# Native module (`Mcp.list` / `Mcp.upsert` / `Mcp.setEnabled` / `Mcp.remove`), configured in each micro-app's Settings tab via `<McpSettingsPanel />` (`@kiriyama-agent/remote-sdk/ui`), never in a global host MCP store. On Windows, `ResolveStdioCommand` automatically wraps `.cmd` / `.bat` launchers (`npx`, `pnpm`, `npm`, `yarn`) via `cmd.exe /d /c` while running native `.exe` binaries directly, with a `60s` `ConnectTimeout` for first-run package downloads.
  - **[CN]** MCP 服务由各微应用的 C# Native 模块各自持久化与管理连接池，前端统一复用 `@kiriyama-agent/remote-sdk/ui` 的 `<McpSettingsPanel />`（支持 `presets` 一键接入）。Windows 平台下 `ResolveStdioCommand` 自动将 `npx` 等 `.cmd`/`.bat` 脚本包装为 `cmd.exe /d /c` 启动，连接超时设为 `60s` 以兼容首次拉包。
- **Built-in WebMCP in `remote-Agent`**:
  - **[EN]** On first initialization (`mcp_servers` key absent in `Maf.Agent/maf.db`), `Maf.Agent`'s `McpToolManager` seeds `builtin-webmcp-devtools` (`npx -y chrome-devtools-mcp@latest --categoryExperimentalWebmcp --categoryExperimentalThirdParty --chrome-arg=--enable-features=WebMCP --no-usage-statistics`), giving the coding Agent 42 Chrome DevTools + `navigator.modelContext` WebMCP tools out-of-the-box. If the user explicitly disables or deletes it, `maf.db` persists their choice and never force-reseeds it.
  - **[CN]** `remote-Agent` 首次初始化时默认预置并启用官方 `WebMCP DevTools`（`chrome-devtools-mcp@latest` + WebMCP 开关），开箱提供 42 个浏览器调试与页面内 `list_webmcp_tools` / `execute_webmcp_tool` 工具；若用户手动关闭或删除，重启后严格尊重用户配置。
- **Host Dev-Only WebMCP Diagnostics (`apps/host-app/vitePluginWebMcp.ts` & `src/dev/webMcpClient.ts`)**:
  - **[EN]** During `vite serve` (`import.meta.env.DEV`), `host-app` exposes a Streamable HTTP JSON-RPC 2.0 WebMCP endpoint at `http://localhost:3000/__webmcp/mcp` (and registers `navigator.modelContext` tools in-page) to inspect routes, Pinia stores, virtual-list DOM density, and layout reflow telemetry. It is gated strictly on dev mode and contributes **zero bytes** to production `dist/`.
  - **[CN]** 开发态下 `host-app` 在 `http://localhost:3000/__webmcp/mcp` 暴露 Streamable HTTP WebMCP 诊断端点（并在页面内注册 `navigator.modelContext`），用于检视宿主路由、Pinia 状态、虚拟列表 DOM 节点密度与重排耗时；严格受 `DEV` 门控，生产构建零体积注入。

### 3.5 Micro-Frontend, Capability Registry & Plugin UI Architecture / 微前端、能力注册表与插件架构
- **Module Federation & Styling**:
  - **[EN]** Use `@module-federation/vite` exclusively. `vue`, `pinia`, `@agent/app-state`, `@agent/locales`, `@agent/design-system`, `@agent/tools`, `@kiriyama-agent/remote-sdk`, and `@kiriyama-agent/plugin-tool` are shared singletons (`singleton: true`). Because remotes render inside the host document without carrying separate Tailwind stylesheets in dev, `apps/host-app/src/style.css` MUST include `@source` directives covering remote `.vue` files (while `kiriyama-pack-remote` packages standalone remote assets for dynamic `.zip` installation).
  - **[CN]** 微前端仅使用 `@module-federation/vite`。`vue`、`pinia`、`@agent/app-state`、`@agent/locales`、`@agent/design-system`、`@agent/tools`、`@kiriyama-agent/remote-sdk`、`@kiriyama-agent/plugin-tool` 必须保持 `singleton: true`。开发态下 `apps/host-app/src/style.css` 必须通过 `@source` 扫描子应用组件类名；独立打包安装走 `kiriyama-pack-remote`。
- **`<KeepAlive>`, `<RemoteBoundary>`, Nav Status Badges & Cross-Page Toasts**:
  - **[EN]** Mounted micro-apps in `host-app` are wrapped in `<KeepAlive>` inside `<RemoteBoundary>` so switching tabs never destroys active AI streams or canvas sessions. Remotes with global window shortcuts (such as `remote-Design`) MUST pause/resume listeners via `onActivated` / `onDeactivated` (or `host.isActive`). Remotes report background activity (`busy` / `warning` / `success` / `error`) through `createRemoteTaskReporter(host)` so the sidebar renders live status badges (e.g. tool calling / waiting for Plan confirmation) and pops an actionable Toast with a jump button when a task finishes while the user is on another tab.
  - **[CN]** 宿主内容区通过 `<RemoteBoundary>` + `<KeepAlive>` 保活已挂载微应用，切换导航不会销毁进行中的 AI 流或画布状态；微应用内的全局快捷键必须配合 `onActivated` / `onDeactivated`（或 `host.isActive`）启停。后台任务统一接入 `createRemoteTaskReporter(host)`，自动驱动侧栏实时状态徽章并在跨页完成时弹出可点击跳转的 Toast 通知。
- **Same-Process Capability Registry (`registerRemoteCapability` / `useCapability`)**:
  - **[EN]** When a micro-app exposes live in-memory capabilities to plugins or peer micro-apps (e.g., `remote-Design` exposing `'com.kiriyama.openpencil.bridge'`), register it via `registerRemoteCapability(capabilityId, impl, { ownerAppId })` from `@kiriyama-agent/remote-sdk`. Consumers read it reactively via `useCapability<T>(capabilityId)` from `@kiriyama-agent/plugin-tool/ui` (or `@kiriyama-agent/remote-sdk`). `host-app` automatically calls `disposeRemoteCapabilities(appId)` when a micro-app unmounts/disables/uninstalls. Never stash cross-app bridges on ad-hoc `window.__xxx` globals.
  - **[CN]** 微应用向外暴露同进程运行时能力（如 `remote-Design` 暴露 `'com.kiriyama.openpencil.bridge'`）必须通过 `@kiriyama-agent/remote-sdk` 的 `registerRemoteCapability` 注册，插件或其他微应用通过 `useCapability<T>` 响应式读取；微应用停用或卸载时由宿主统一调用 `disposeRemoteCapabilities(appId)` 自动回收，严禁私自挂载散乱的 `window.__xxx` 全局变量。
- **Unified Plugin & Vue SFC UI Extensions (`@kiriyama-agent/plugin-tool`)**:
  - **[EN]** All plugins live in independent directories under `tools/` (e.g., `tools/openpencil-plugin/`) and target `@kiriyama-agent/plugin-tool` — never define plugin tools inside micro-app source trees. Plugins declare RFC 4122 `guid`, optional `dependencies: [{ id, guid }]`, two-dimensional scoping (`platforms: ('desktop' | 'browser')[]` × `appIds: string[]`), `tools`, `skills`, and optional `uiExtensions` (e.g., `slot: 'agent:composer:toolbar'`). `kiriyama-pack-plugin` compiles `.vue` Single-File Components natively via `@vue/compiler-sfc` (ensure a `tsconfig.json` exists in the plugin folder if using workspace path aliases during host desktop builds).
  - **[CN]** 所有工具与 UI 扩展插件必须在 `tools/` 下独立开发并基于 `@kiriyama-agent/plugin-tool` 编写，严禁塞回微应用内部（例如 `remote-Design` 只暴露 `OpenPencilBridge` 与内置离线 `@iconify-json/guidance` 图标能力，具体 `pencil_*` 工具与 `AgentCanvasPicker.vue` 插槽组件全部收敛在 `tools/openpencil-plugin/`）。插件必须声明 `guid`、二维权限（`platforms` × `appIds`），由 `kiriyama-pack-plugin`（内置 Vue SFC 编译器）打包进 `.dist/*.zip`。

### 3.6 High-Performance UI, Filesystem & Workspace Contracts / 高性能 UI、文件系统与工作区契约
- **Chat Virtual Scrolling & Memory Discipline (`VirtualList` / `MarkdownRender` / `AgentTrace`)**:
  - **[EN]** Message and log lists MUST use `VirtualList` from `@agent/design-system`. `VirtualListItem` measures height from `ResizeObserverEntry.borderBoxSize` (never synchronous `getBoundingClientRect()` inside observer callbacks), coalesces height commits in a single `requestAnimationFrame`, and applies `[contain:layout_style]`. `AgentTrace` must avoid FLIP `<TransitionGroup>` or `scrollHeight` JS animations on streaming tool steps; `AgentStepRow` keeps diffs collapsed by default (`diffOpen = false`). `MarkdownRender` in streaming chats must use `node-virtual="auto"` and `:typewriter="false"`. Store non-reactive trace/attachment payloads with `markRaw` and convert large base64 previews to revocable `blob:` URLs (LRU-capped).
  - **[CN]** 消息与日志列表必须使用 `@agent/design-system` 的 `VirtualList`：`VirtualListItem` 只读 `ResizeObserverEntry.borderBoxSize` 并按单帧 `rAF` 合并高度提交、开启 CSS `contain`，禁止在回调内同步调 `getBoundingClientRect()` 引发强制重排。`AgentTrace` 禁止对高频流式步骤使用 FLIP `<TransitionGroup>` 或 `scrollHeight` 高度动画，`AgentStepRow` 默认折叠 diff；`MarkdownRender` 开启 `node-virtual="auto"` 且关闭 `:typewriter="false"`；消息附件与步骤快照使用 `markRaw` + LRU `blob:` URL 控制内存峰值。
- **Filesystem Port (`@agent/fs` & `@agent/fs-node`) & Projects**:
  - **[EN]** Business code depends ONLY on `@agent/fs` (`getFileSystem()` for active project root, `getAppFileSystem()` for app root, `activateProject(id)` to switch; throws `no_active_project` if none active). Projects are application entities from `ProjectStore`, never inferred from top-level disk folders. `readTree` and `list_dir` enforce `IGNORED_NAMES` and `DEFAULT_TREE_LIMITS` (`maxDepth: 12`, `maxNodes: 5000`), walking via `readdirEntries` serially to prevent IPC/memory spikes. Mutating fs tools return `{ content, change }` where `change` is UI-only diff metadata and never enters model prompts.
  - **[CN]** 业务代码只依赖 `@agent/fs` 契约（`getFileSystem()` 取当前激活项目根，未激活必抛 `no_active_project`）。Agent 项目来自 `ProjectStore`，禁止从目录反推。`readTree` 与 `list_dir` 强制跳过 `IGNORED_NAMES` 并受 `DEFAULT_TREE_LIMITS` 约束，使用 `readdirEntries` 串行遍历。写文件工具返回的 `change` 仅供 UI 渲染 Diff，严禁拼入模型 Prompt。
- **DiffView, Editor Tabs, Composer, Shell & i18n**:
  - `DiffView` 必须从子路径 `@agent/design-system/diff-view` 通过 `defineAsyncComponent` 懒加载。
  - 编辑器多标签 `tabs: OpenFile[]` 各自持有未保存缓冲，切换标签不得重读磁盘；外部工具改盘通过 `applyExternalChange` 更新视图与保存基线而不二次写盘。
  - `ChatComposer` 中 `@` 引用（文件或 OpenPencil 图层）及插件插槽贡献（`PluginPromptContribution`）以结构化引用块注入消息，焦点始终留在输入框；粘贴图片发送前自动压缩为长边 `<= 1600px` JPEG，工具截图（`capture_screenshot`）默认截取微应用容器并排除 `data-snapshot-ignore`。
  - `run_command` / `run_ssh` 仅在 `capabilities.shell` 可用时注册，单次命令超时（默认 120s）必须小于 C# `ClientToolBroker` 等待上限（180s）。
  - `vue-i18n` 词条中 `@`、`|`、`{`、`}` 为语法保留字，字面量 `@` 必须写为 `{'@'}`。
  - `apps/desktop` 的 `electron.vite.config.ts` 主进程构建必须将无独立编译产物的内部源码包（如 `@agent/fs`、`@agent/fs-node`、`@agent/platform`、`@kiriyama-agent/remote-sdk`、`@kiriyama-agent/plugin-tool`）保留在打包范围内，而将 `electron`、`node:sqlite`、`node-api-dotnet` 等原生运行时保持 external。

---

## 4. AI Coding Rules & Constraints / AI 编码强制规范

1. **Clean Architecture in Native Modules / 原生模块分层严格性**:
   - **[EN]** Inside `apps/remote-*/native/`, `Domain` must have ZERO dependencies on `Infrastructure` or `Native`. Keep C# code concise, readable, and free of bloated fallback chains; add xUnit tests in `native/tests/` for every new runtime behavior.
   - **[CN]** 各微应用 `native/` 目录下，`Domain` 层严禁依赖 `Infrastructure` 或 `Native`。优先做减法，保持代码与注释简明清晰，杜绝冗余兜底分支；新增运行时逻辑必须在 `native/tests/` 补充 xUnit 单测。
2. **Database & Runtime Isolation / 数据库与运行时强隔离**:
   - **[EN]** Never share SQLite files across micro-apps or put micro-app / MAF tables in `apps/desktop/src/main/db/schema.ts`. Each native module owns `<userData>/Maf.<App>/maf.db`; each frontend store consumer owns `<userData>/stores/<appId>.db`.
   - **[CN]** 严禁跨微应用共用 SQLite 文件，严禁把微应用或 MAF 的表塞入宿主 `apps/desktop/src/main/db/schema.ts`。
3. **Micro-frontend & Capability Decoupling / 微前端与跨应用能力解耦**:
   - **[EN]** Never import one micro-app's source files into `host-app` or another micro-app. Share contracts via `@agent/platform` / `@kiriyama-agent/remote-sdk`, UI via `@agent/design-system`, and live cross-app runtime services via `registerRemoteCapability` / `useCapability`.
   - **[CN]** 严禁在宿主或微应用之间直接跨目录 import 彼此源码。契约走 `@agent/platform` 与 `@kiriyama-agent/remote-sdk`，通用组件走 `@agent/design-system`，运行期跨应用能力交互走 `registerRemoteCapability` / `useCapability`。
4. **Oxlint Zero-Warning Gate & Side-Effect Isolation / 静态检查零警告与副作用隔离**:
   - **[EN]** Enforced via `pnpm lint` (`oxlint -c ./.oxlintrc.json --deny-warnings apps`). `.vue` components are strictly forbidden from calling `fetch`, `XMLHttpRequest`, `WebSocket`, `EventSource`, `localStorage`, or `sessionStorage` directly — encapsulate I/O inside `src/services/*`, `src/composables/use*.ts`, or SDK clients.
   - **[CN]** 提交前必须通过 `pnpm lint`（0 warning 门禁）与 `pnpm typecheck:fe`。`.vue` 组件内严禁直接调用 `fetch`、`WebSocket`、`localStorage` 等浏览器底层 I/O，必须封装进 `services`、`composables` 或 SDK 客户端。
5. **Client Tool & Plan Waiter Idempotency / 异步回填幂等性**:
   - **[EN]** `SubmitToolResult` and `SubmitPlanDecision` return `bool` (`accepted`) and MUST NOT throw on late/unknown IDs after cancellation or window reload.
   - **[CN]** `SubmitToolResult` 与 `SubmitPlanDecision` 必须返回 `bool` 表示是否被当前在途回合接收，遇到取消或重载后的过期 ID 严禁抛异常。
6. **Zero Hardcoding / 严禁硬编码**:
   - **[EN]** Never hardcode ports/origins (use `apps/host-app/.env.*` via Vite `envDir`), context caps, round limits (read from `agentBridge.settings`), or mock fallback data in business code.
   - **[CN]** 严禁在业务代码中硬编码端口地址（统一走 `apps/host-app/.env.*`）、轮数/上下文上限（统一走设置持久化）或兜底假数据。
7. **Verification Checklist Before Finishing / 改动完成前必跑校验**:
   - C# 原生模块改动：`dotnet test Platform.slnx -c Release`（若需在打包微应用中生效，同步执行 `pnpm pack:remotes`）。
   - 前端 / 插件 / 桌面壳改动：`pnpm lint` + `pnpm typecheck:fe`（涉及 Electron 主进程或 preload 时执行 `pnpm --filter desktop build`）。
