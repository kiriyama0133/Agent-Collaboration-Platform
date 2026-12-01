# AI Agent Development Guidelines / AI Agent 开发指南

## 1. Project Overview / 项目概览
**[EN]** This is an AI-driven Agent collaboration and workflow orchestration platform. It features Chat, Agent Studio, Workflow, and Knowledge base modules. The system adopts a microservices architecture (backend) and micro-frontend architecture (frontend), strictly following Domain-Driven Design (DDD) and Clean Architecture principles.
**[CN]** 这是一个基于 AI 的 Agent 协作与工作流编排平台，包含 Chat 聊天、Agent Studio、Workflow 编排、Knowledge 知识库等核心模块。系统采用微服务架构（后端）与微前端架构（前端），严格遵循领域驱动设计（DDD）和整洁架构（Clean Architecture）原则。

## 2. Tech Stack / 核心技术栈
- **Infrastructure / 基础设施**: Docker / Podman (Orchestration via aspire docker nuget tools), Nginx (Reverse Proxy & Static Hosting / 反向代理与静态资源托管), PostgreSQL (Multiple instances / 多实例), MinIO / Aliyun OSS / S3 / Cloudflare R2 (Object Storage / 对象存储).
- **Backend / 后端**: C# / .NET (based on `Gencos.CleanArchitecture.Template`), YARP (API Gateway), Keycloak (OIDC / SSO), RabbitMQ (Message Broker).
- **Frontend / 前端**: TypeScript, Monorepo. Micro-frontend using `@module-federation/vite` **only** — `qiankun` is explicitly NOT used.
- **Authentication / 认证**: 
  - **[EN]** Frontend uses `Identity/SSO` for auth and routing. The main app (`host-app`) registers remote micro-apps exclusively via `@module-federation/vite`. Backend `Identity Layer` acts as a proxy for login. Cookie passes Identity to `liff server`, Token is stored in `liff server`.
  - **[CN]** 前端使用 `Identity/SSO` 进行鉴权和路由。主应用（`host-app`）**仅通过 `@module-federation/vite`** 注册微应用，**不使用 `qiankun`**。后端 `Identity Layer` 代理登录。Cookie 传递 Identity 给 `liff server`，Token 保存在 `liff server`。

## 3. System Architecture & Modules / 系统架构与模块

### 3.1 Traffic & Gateway / 流量与网关层
- **Nginx**: Single entry point for all external traffic. Handles static web resource hosting for agent tools.
- **Identity & Access Layer**: ASP.NET Core Platform DFF. Handles OIDC, Token, Session, and Permissions. Keycloak Server issues tokens, groups, and roles.
- **YARP API Gateway**: Handles routing, authentication, rate limiting, and concurrency limits.

### 3.2 Backend Microservices / 后端微服务
**[EN]** Follow strict Clean Architecture layers (`src/WebApi`, `src/Worker`, `Application`, `Domain`, `Infrastructure`, `Contracts`, `Aspire`).
**[CN]** 必须严格遵守整洁架构分层（`src/WebApi`, `src/Worker`, `Application`, `Domain`, `Infrastructure`, `Contracts`, `Aspire`）。

**Service Divisions / 服务划分**:
- `UserServer`: User management, Tenant/Workspace, User preferences, Quota calculation.
- `MauService`: Agent management and orchestration.
- `Conversation/Thread`: Chat history between User, Chat, and Agent.
- `FileServer`: File service, upload/download.

**Data & Messaging / 数据与消息**:
- **[EN]** In-process events use `IScopedMediator`. Cross-process events use `RabbitMQ`. `Outbox` pattern is mandatory to solve dual-write inconsistency. `Saga Orchestrator` acts as an independent consumer, subscribing to MQ events and producing commands.
- **[CN]** 进程内事件使用 `IScopedMediator`。跨进程事件使用 `RabbitMQ`。强制使用 `Outbox` 模式解决双写不一致问题。`Saga 协调器`作为独立消费者，订阅 MQ 事件并产生命令。
- **Workers / 后台任务**: `UserServer Worker`, `Conversation Worker`, `FileServer Worker` for async updates and notifications.
- **AI/CQRS**: `Efficient` for Write Model, `dopper` for Read Model. Use `Gridify` for advanced filtering and query construction.
- **Agent Turn Pipeline / 回合执行**: `ChatTurnRunner` is orchestration only — assemble, run rounds, emit lifecycle events, persist. Mechanics live in `Application/Agent/Turns/`: `TurnPolicy` (round limits and whether client tools are allowed), `TurnStreamReader` (one model round → structured events), `ToolCallExecutor` (local vs client-proxied tool, truncation, trace), `TurnTranscript` (cross-yield state). Chat and agent behaviour must differ **only** through `TurnPolicy.For(agentId)` — `ConversationAgents.Default` gets the chat policy with client tools disabled, any other `AgentId` (a project id) gets the agent policy. Never branch on "chat vs agent" inside the runner or the reader.
- **[CN]** `ChatTurnRunner` 只负责编排：装配、跑回合、发生命周期事件、落库；具体机制在 `Application/Agent/Turns/`：`TurnPolicy`（轮数与是否接受前端工具）、`TurnStreamReader`（单轮流 → 结构化事件）、`ToolCallExecutor`（本地/前端代理工具、截断、trace）、`TurnTranscript`（跨 yield 状态）。Chat 与 Agent 的差异**只能**通过 `TurnPolicy.For(agentId)` 表达：`ConversationAgents.Default` 走 chat 策略且关闭前端工具，其他 `AgentId`（项目 id）走 agent 策略。runner 与 reader 内部禁止出现「chat / agent」分支。

### 3.3 Frontend Architecture / 前端架构
- **Micro-frontend / 微前端**: Uses `@module-federation/vite` exclusively — no `qiankun`. Main app (`host-app`) handles routing and global state; remote apps are loaded as federated modules, never as runtime-injected sub-apps.
  - **[CN]** 微前端**统一使用 `@module-federation/vite`，不使用 `qiankun`**。宿主应用（`host-app`）负责路由与全局状态；子应用以联邦模块形式加载。
  - **[EN]** Federated types (dev): each remote compiles its exposes and serves them at `<origin>/@mf-types.zip`; the host downloads them on startup. A `Failed to download types archive from "..."` line therefore does **not** mean the federation config is wrong — it means that remote's own `vue-tsc` run failed, so no zip was written. Diagnose with `pnpm --filter <remote> typecheck` inside that app, not by touching `vite.config.ts`. The host consumes remotes through hand-written `declare module 'remote_chat/*'` in `src/vite-env.d.ts` and never includes `@mf-types` in its `tsconfig`, so the downloaded types are editor hints only — they do not gate the build.
  - **[CN]** 联邦类型（dev）：每个子应用编译自己的 exposes，在 `<origin>/@mf-types.zip` 提供；宿主启动时下载。因此 `Failed to download types archive from "..."` **不代表**联邦配置有问题，而是那个子应用自己的 `vue-tsc` 跑失败了、zip 根本没生成。排查方式是去那个应用跑 `pnpm --filter <remote> typecheck`，不要改 `vite.config.ts`。宿主消费子应用走的是 `src/vite-env.d.ts` 里手写的 `declare module 'remote_chat/*'`，`tsconfig` 也不包含 `@mf-types`，所以下载到的类型只是编辑器提示，不参与构建。
  - **[EN]** Remote styling: a remote's exposed component runs inside the host page, and the remote does **not** carry its own stylesheet with it. Every Tailwind utility used by a remote's markup must therefore be generated by the host — `apps/host-app/src/style.css` needs one `@source "../../<remote>/src/**/*.vue"` line per remote app. Forgetting it fails silently: classes that also appear in the host still work, the rest just do nothing, so the UI looks "half-styled" or collapses with no error anywhere. Adding a new remote app is a two-line change: `vite.config.ts` `remotes` **and** a `@source` line here.
  - **[CN]** 子应用样式：远端被 expose 的组件是在宿主页面里渲染的，它**不会**把自己的样式表一起带过来。所以子应用标记里用到的每个 Tailwind 工具类都必须由宿主生成——`apps/host-app/src/style.css` 里每个子应用要有一行 `@source "../../<remote>/src/**/*.vue"`。漏了是静默失效：宿主里也出现过的类还能生效，其余的等于没写，界面「半边没样式」或者直接塌掉，任何地方都不报错。新增一个子应用是两处改动：`vite.config.ts` 的 `remotes`，**以及**这里的 `@source` 行。
  - **[EN]** Remote render failures must be visible: a remote that throws during render gets its subtree blanked by Vue, leaving the host's `<main>` empty and — because the update aborts midway — the previously mounted app stuck on screen. Every remote mounted inside the host's content area goes through `RemoteBoundary`, which captures the error, shows the message plus a retry, and is keyed by `activeApp` so switching apps always resets it. Never mount a remote directly into `<main>`.
  - **[CN]** 远端渲染错误必须可见：远端在 render 期抛错时 Vue 只会把那一棵子树置空，宿主 `<main>` 剩一块白；更糟的是这次更新中途断了，上一次挂载的应用会停在原地（点别的应用也不切换）。宿主内容区的远端一律走 `RemoteBoundary`：它接住错误、显示消息 + 重试，并按 `activeApp` 做 key，切换时必然重置。不要把远端直接挂进 `<main>`。
  - **[EN]** Dev dependency optimization is per-origin: Vite rewrites a bare import into `/node_modules/.vite/deps/...`, which only resolves on the server that owns that cache. So a module must be served by its own app's origin. Any dependency with top-level `await` (the agent's OPFS stack, `@cogineai/mafs-*`) also forces `optimizeDeps.esbuildOptions.target: 'esnext'` — Vite's default `chrome87` cannot express TLA, esbuild fails hard, and the whole re-optimization aborts, which surfaces as a single confusing line in an unrelated app's log. Keep that option on every app whose graph can reach such a dep.
  - **[CN]** dev 的依赖预构建是按 origin 隔离的：Vite 把裸导入改写成 `/node_modules/.vite/deps/...`，这个路径只在拥有那份缓存的服务器上有效，所以模块必须由它自己应用的 origin 提供。另外凡是依赖链里有顶层 `await` 的（agent 的 OPFS 栈 `@cogineai/mafs-*`），必须配 `optimizeDeps.esbuildOptions.target: 'esnext'`——Vite 默认的 `chrome87` 表达不了 TLA，esbuild 直接判错、整次重预构建失败，报错还只会以一行无关应用的名字出现。凡是依赖图能到达这类包的应用都要保留该配置。
- **State Management / 状态管理**:
  - **[EN]** `vue` and `pinia` MUST be configured with `singleton: true` in Module Federation (`shared`). This guarantees all host and remote applications share a single Vue and Pinia runtime instance while keeping each application's internal Store definitions naturally isolated. For global states (logged-in user info, theme, locale/language, etc.), a single authoritative source of truth MUST be established by the Host application (`host-app`). The global state lives in the shared package `@agent/app-state`, which exports the single Pinia instance and the `globalStore` instance; the Host initializes it at startup. `@agent/app-state` MUST be declared as a singleton in federation `shared` so every micro-app gets the same instance. Remote applications import `globalStore` from `@agent/app-state` and must never import federated module ids such as `host_app/*` as source imports.
  - **[CN]** 必须在 Module Federation 配置中将 `vue` 和 `pinia` 设置为 `singleton: true`。这确保所有应用共享同一个 Vue 和 Pinia 运行时实例，为跨应用状态共享奠定基础；同时各个应用内部的 Store 定义本身是天然隔离的，互不干扰。对于登录用户信息、主题、语言等全局状态，必须建立一个单一的、权威的数据源，由宿主应用（`host-app`）担任该角色。全局状态统一定义在共享包 `@agent/app-state`（导出唯一的 Pinia 实例与 `globalStore`），由宿主在启动时初始化；该包必须在 `shared` 中声明为 `singleton: true`，保证各微应用拿到同一实例。远程应用从 `@agent/app-state` 导入 `globalStore`，严禁把 `host_app/*` 这类联邦模块名当源码路径导入。
- **Environment Variables / 环境变量**: Single source of truth is `apps/host-app/.env.development` and `apps/host-app/.env.production`. Every frontend app points its Vite `envDir` at `apps/host-app`, so remotes and shared packages read the same values. Backend entry (`VITE_API_BASE_URL`), micro-app origins and timeouts live only there — no hardcoded URLs or `localhost` ports in code or `vite.config.ts`.
  - **[CN]** 环境变量唯一来源是 `apps/host-app/.env.development` 与 `apps/host-app/.env.production`。所有前端应用的 Vite `envDir` 均指向 `apps/host-app`，子应用与公共包读到同一份值。后端入口（`VITE_API_BASE_URL`）、微应用地址、超时时间只在这里定义，代码与 `vite.config.ts` 中不允许硬编码地址或端口。
- **Long Lists / 长列表**: message and log lists MUST use `VirtualList` from `@agent/design-system` instead of hand-written scroll math. It is built on `@vueuse/core`'s `useVirtualList` with `overscan: 5`, measures real item heights via `ResizeObserver` (items are variable-height, so no fixed-size assumption), and exposes `followLatest` for chat-style bottom anchoring. Every consumer must pass a stable `itemKey`; keys are the measurement cache. Apps must not reimplement stick-to-bottom logic.
  - **[CN]** 消息与日志列表必须使用 `@agent/design-system` 的 `VirtualList`，不再手写滚动计算。它基于 `@vueuse/core` 的 `useVirtualList`，`overscan: 5`，用 `ResizeObserver` 量真实高度（元素高度不固定，不能假设定高），并暴露 `followLatest` 做聊天式贴底。调用方必须传稳定 `itemKey`，key 同时是测量缓存；各应用不允许再自己实现贴底判断。
- **Drag & Drop / 拖拽**: Use native HTML5 DnD (`draggable` + `dragstart`/`dragover`/`drop`) for "move A into/next to B" interactions such as file-tree moves. Ark UI's `TreeView` exposes **no** drag API, and `@zag-js/dnd` is a pre-release with no Ark UI Vue wrapper — it must not be introduced. `@vueuse/core`'s `useDraggable` moves a single element via transform and is therefore **forbidden** for node moves (it answers "drag this floating panel", not "move A to B"). Drag state must be provided once at the tree root and injected by recursive nodes, so exactly one drop target is highlighted. Drop semantics are `before` / `after` / `inside`; components emit `{ source, target, position }` and must not compute file-system paths — path arithmetic and the "don't drop a directory into its own subtree" guard belong to the consumer, with the cycle check enforced in the component.
  - **[CN]** 「把 A 移到 B 里面/旁边」这类交互（如文件树移动）必须用原生 HTML5 DnD（`draggable` + `dragstart`/`dragover`/`drop`）。Ark UI 的 `TreeView` **没有**拖拽 API，`@zag-js/dnd` 仍是预发布且没有 Ark UI 的 Vue 封装，**不得引入**。`@vueuse/core` 的 `useDraggable` 只是用 transform 移动单个元素，**禁止**用于节点移动（它解决的是「拖一个浮层」，不是「把 A 移到 B」）。拖拽状态必须在树的根上 provide、由递归节点 inject，保证任何时刻只有一个落点高亮。落点语义固定为 `before` / `after` / `inside`；组件只 emit `{ source, target, position }`，**不计算文件系统路径**——路径换算属于调用方，但「不能把目录放进自己的子树」这类成环校验必须在组件里拦住。
- **Apps**: `host-app` (Host), `remote-Chat`, `remote-Agent`, Workflow, Knowledge.
- **Packages (Shared) / 公共包**:
  - `design-system`: Unified UI specifications (`@ark-ui/vue` headless primitives + `shadcn-ui` + `tailwindcss`).
  - `locales`: Single source of truth for i18n — shared `vue-i18n` instance plus `zh-cn` / `en` message packs. Must be declared as a Module Federation `singleton: true` shared module so host and remotes resolve the same i18n runtime.
  - `auth-clients` / `api-client`: Unified request handling and auth. Frontend uses `open-clients` to implement Gridify advanced filtering.
  - `contracts`: TypeScript types generated from backend DTOs.
  - `shared-store`: Cross-app state management.
  - `telemetry`: Monitoring and error reporting.
  - `services`: Platform APIs (Agent management, Knowledge base, etc.).
  - `agent-runtime`: Handles LLM conversation and tool execution.
  - `workflow-runtime`: Executes graph-based workflows.
  - `fs`: Filesystem port. Business code depends only on the contract (`FileSystem`, `readTree`, `FileSystemError`) and gets the instance from `getFileSystem()`; it never touches a concrete backend. What the composition root registers is a `FileSystemBackend` with **two** entries: `app()` returns the app root (where `projects.json` and the project folders live) and `project(id)` returns one project's file root. `getFileSystem()` means "the **currently active project's** root" and `getAppFileSystem()` means the app root; `activateProject(id)` is the only way to switch. Calling `getFileSystem()` with no active project must fail with `no_active_project` instead of silently falling back to the app root. The OPFS backend is a separate entry point `@agent/fs/opfs`: UI code must never import it, and an Electron IPC backend plugs into the same port with zero call-site changes. Directory layout constants (`PROJECTS_DIR`, `MANIFEST_PATH`) live only in `layout.ts` — no other file may repeat those literals.
  - **[CN]** `@agent/fs` 是文件系统端口。业务代码只依赖契约（`FileSystem`、`readTree`、`FileSystemError`），实例从 `getFileSystem()` 取，不接触任何具体后端。组合根注册的是 `FileSystemBackend`，它必须有两个入口：`app()` 返回应用根（`projects.json` 与项目目录所在层），`project(id)` 返回单个项目的文件根。`getFileSystem()` 的语义是「**当前激活项目**的根」，`getAppFileSystem()` 才是应用根；切换项目只能走 `activateProject(id)`。没有激活项目时 `getFileSystem()` 必须抛 `no_active_project`，不允许静默回退到应用根。OPFS 实现是独立入口 `@agent/fs/opfs`，UI 代码严禁直接 import；将来 Electron 的 IPC 后端接入同一个端口，调用方无需改动。目录布局常量（`PROJECTS_DIR`、`MANIFEST_PATH`）只允许定义在 `layout.ts`，其他文件不得再写字面量。
  - `agent-projects`: An **agent project is an application-level entity, not a folder**. The list comes from the `ProjectStore` port (`list` / `create` / `rename` / `remove`), which the web backend implements over `projects.json` in the app root; every project owns an isolated file root at `projects/<id>`, so two projects can never see each other's files. Deriving the project list from the file system (e.g. "every top-level directory is a project") is **forbidden** — a folder the user creates in the editor must never appear as a project. Manifest writes must be serialized, because each mutation rewrites the whole file. Desktop only replaces the `ProjectStore` and `FileSystemBackend` implementations; the upper layers must not change.
  - **[CN]** **agent 项目是应用层实体，不是目录**。列表来自 `ProjectStore` 端口（`list` / `create` / `rename` / `remove`），web 后端用应用根下的 `projects.json` 实现；每个项目在 `projects/<id>` 拥有独立的文件根，两个项目永远看不到对方的文件。**禁止**从文件系统推导项目列表（例如「一级目录就是项目」）——用户在编辑器里新建的文件夹绝不能出现在项目列表里。清单每次改动都要重写整个文件，因此写操作必须串行。接 desktop 时只替换 `ProjectStore` 与 `FileSystemBackend` 的实现，上层不得改动。
  - `agent-conversations`: A conversation is owned by an agent through `Conversation.AgentId`, and that field is the only scoping key. The agent workspace uses the **project id** as `AgentId`; Chat uses `DEFAULT_AGENT_ID` (`maf-assistant`). Both `CreateConversation` and `GetConversations` must pass it explicitly — omitting it silently drops the conversation into the default bucket and the two surfaces start sharing one list. Opening a project is what binds the session (`setProject`), and entering a project restores its most recent conversation from `GetMessages`; history must always come from the backend, never from a local cache. Switching conversation while a turn is streaming is refused, otherwise the reply lands in the wrong conversation.
  - **[CN]** 会话通过 `Conversation.AgentId` 归属到某个 agent，这个字段是唯一的隔离依据。agent 工作区用**项目 id** 作 `AgentId`，Chat 用 `DEFAULT_AGENT_ID`（`maf-assistant`）。`CreateConversation` 与 `GetConversations` 都必须显式传它——省略就会静默落进默认桶，两个前端从此共用一份会话列表。打开项目即绑定会话（`setProject`），进入项目时用 `GetMessages` 恢复最近一条会话；历史只能来自后端，不允许用本地缓存拼。本轮正在流式输出时拒绝切换会话，否则回复会写进另一条会话。
  - `fs/tools`: Client-side agent tools live in `@agent/fs/tools` as pure declarations (`name` / `description` / JSON Schema) plus an `execute` bound to the `FileSystem` port — never to OPFS directly, so an IPC backend gets the same tool set for free. Because the port resolves to the active project's root, the tool set always operates inside the currently open project and needs no project parameter of its own. The backend only proxies: declarations are registered per SignalR connection, `tool_call` goes out on the stream, the frontend executes and calls `SubmitToolResult`. Access is explicit: `createFileSystemTools('readwrite')` enables `write_file` / `edit_file` / `create_dir` / `delete_entry`, and `'readonly'` must remain the default for any new composition root.
  - **[CN]** 前端 agent 工具放在 `@agent/fs/tools`，只有声明（`name` / `description` / JSON Schema）+ 绑定 `FileSystem` 端口的 `execute`，不直接碰 OPFS——将来 IPC 后端直接复用同一套工具。端口解析到的就是当前激活项目的根，因此这套工具永远只作用于打开中的项目，自身不需要项目参数。后端只做代理：声明按 SignalR 连接注册，`tool_call` 走流下发，前端执行后调 `SubmitToolResult` 回填。权限必须显式声明：`createFileSystemTools('readwrite')` 才开 `write_file` / `edit_file` / `create_dir` / `delete_entry`，任何新的组合根默认一律 `'readonly'`。
  - `fs/tools` write semantics: every mutating tool returns `{ content, change }` — `content` is the only thing sent back to the model, `change` (`{ path, before, after }`) is UI-only and must never enter the prompt, or one edit costs two copies of the file in tokens. A write that leaves the content identical must omit `change` so no empty diff is rendered. `edit_file` is literal, not regex, and must fail loudly on zero matches or on multiple matches without `replace_all` — silently replacing the first hit edits the wrong line.
  - **[CN]** 写工具的返回分两半：`content` 回填给模型，`change`（`{ path, before, after }`）只给 UI 渲染 diff，**绝不能进 prompt**——否则一次改动要在 token 里塞两份文件。写入后内容没变就不要带 `change`，避免渲染一个空 diff。`edit_file` 走字面量匹配而不是正则；零匹配、或多处匹配且没开 `replace_all` 时必须直接报错——悄悄替换第一处就是在改错误的行。
  - **Diff Rendering / 变更展示**: Diffs are rendered with `vue-diff-next` wrapped in `@agent/design-system`'s `DiffView`. That component lives behind the sub-path export `@agent/design-system/diff-view` and **must be loaded with `defineAsyncComponent`**: its highlighter bundle is ~46 kB and no screen needs it until a file actually changed. The main `@agent/design-system` entry intentionally exports only `countLineChanges` from that folder — re-exporting `DiffView` from the index would drag the highlighter into every app that imports a button. Diff colors follow the app theme (`theme` prop, no implicit dark default).
  - **[CN]** diff 用 `vue-diff-next`，由 `@agent/design-system` 的 `DiffView` 封装。该组件只从子路径 `@agent/design-system/diff-view` 导出，且**必须用 `defineAsyncComponent` 加载**：高亮语法表约 46 kB，没改文件之前谁也不需要它。主入口只从该目录导出 `countLineChanges`——把 `DiffView` 塞进 index 会让每个只 import 一个按钮的应用都背上高亮包。配色跟随应用主题（`theme` 属性），不允许隐式默认深色。
  - **External file changes / 外部改动回写视图**: when an agent tool writes a file, the view updates through `applyExternalChange`, which refreshes the tree and touches `content` / `savedContent` **without writing to disk again** — the tool already wrote it. If the editor has unsaved edits, keep the user's text but still move the saved baseline to the new content, otherwise `dirty` stays false and the next save silently reverts the agent's work.
  - **[CN]** agent 工具落盘后由 `applyExternalChange` 回写视图：刷新文件树、更新 `content` / `savedContent`，但**不再写一次盘**（工具已经写完了）。编辑器有未保存改动时保留用户文本，同时把基线更新成新内容——否则 `dirty` 会算成 false，用户下一次保存就把 agent 的改动悄悄覆盖回去。
  - `platform`: `@agent/platform` is the **only** place that knows whether we run in a browser or inside the desktop shell. `detectRuntime()` returns `{ kind, capabilities }`, and the single source of truth is the preload bridge (`window.agentBridge`) — never the user agent (Electron's UA also claims Chrome), and never a second ad-hoc check elsewhere. UI branches on capabilities (`storage`, `workspaceExport`), never on `kind`. Hiding the export button on desktop is a capability decision, not a guess about the environment.
  - **[CN]** `@agent/platform` 是**唯一**知道「跑在浏览器还是桌面壳里」的地方。`detectRuntime()` 返回 `{ kind, capabilities }`，判定只看 preload 有没有注入 `window.agentBridge`——不看 UA（Electron 的 UA 里也写着 Chrome），也不允许在别处再判一次。UI 只能按能力（`storage`、`workspaceExport`）分支，不允许按 `kind` 分支。桌面端不显示导出按钮是「能力不同」，不是对环境的一次猜测。
  - `workspace-export`: Exporting the workspace is a **web-only capability**. `@agent/fs/archive` walks the active project through the port and writes the zip in the browser: native `CompressionStream('deflate-raw')` per entry with a store fallback, UTF-8 name flag (bit 11), and explicit directory entries so empty folders survive. It **must** be loaded with a dynamic `import()` — the packer is dead weight until the button is pressed. The button only appears when `capabilities.workspaceExport === 'archive'`; desktop replaces it with a native save dialog. Archives are text-only because the port only exposes `readText`; binary assets require adding a binary method to the port first, not guessing an encoding here.
  - **[CN]** 导出工作区是 **web 专有能力**。`@agent/fs/archive` 通过端口遍历当前项目，在浏览器里直接写 zip：逐条用原生 `CompressionStream('deflate-raw')`、压缩不划算就退回 store、文件名打 UTF-8 标记（bit 11）、空目录写显式条目。它**必须**用动态 `import()` 加载——没人按按钮之前，打包器就是白背的体积。按钮只在 `capabilities.workspaceExport === 'archive'` 时出现；桌面端换成原生保存框。压缩包只含文本，因为端口只有 `readText`；要放二进制资源得先给端口加二进制方法，而不是在这里猜编码。
  - `chat-composer`: the agent input is `ChatComposer` (Ark UI `Popover` as the shell + a command-style list), not a bare `<textarea>`. `@` opens the file panel: the anchor is the input card, the panel opens upwards at the same width, and focus **stays in the textarea** (`autoFocus: false`, `initialFocusEl: () => false`) because the textarea itself is the search box. `@` only triggers at line start or after whitespace, otherwise email addresses would open it. Keyboard contract: ↑/↓ move, Enter/Tab picks, Esc dismisses that token and does not re-open until a new `@` is typed, Enter with the panel closed sends, Shift+Enter is a newline, IME composition never has its keys stolen. Picked files become removable chips and reach the model as **paths only** (`[引用文件]` block) — inlining contents usually means paying for the same file twice. The file list is rescanned on every panel open, since nothing notifies the composer when the tree changes.
  - **[CN]** agent 输入框是 `ChatComposer`（Ark UI `Popover` 做外壳 + command 式列表），不是裸 `<textarea>`。`@` 打开文件面板：锚点是输入卡片、面板朝上展开且与卡片同宽、**焦点始终留在 textarea**（`autoFocus: false`、`initialFocusEl: () => false`），因为 textarea 本身就是搜索框。`@` 只在行首或空白之后触发，否则邮箱地址会把面板弹出来。键盘约定：↑/↓ 移动、Enter/Tab 选中、Esc 关掉当前 token 且在打出新的 `@` 前不重开、面板关闭时 Enter 发送、Shift+Enter 换行、输入法组合过程中不抢键。选中的文件变成可删除的 chip，送给模型时只带**路径**（`[引用文件]` 块）——把内容拼进去通常等于同一个文件付两遍 token。文件列表每次打开面板都重扫：文件树变了没有任何东西会通知输入框。

## 4. Domain Models & Use Cases / 领域模型与用例

### 4.1 User Aggregate Root / 用户聚合根
- **Properties**: `UserId` (GUID, Keycloak provided), `Username`, `Email`, `Status` (active/inactive/unactivated), `Phone`, `TenantId` (FK, company).
- **Methods**: `UpdateUserProfile`, `DeleteUser` (soft delete), `Deactivate`, `Activate`.

### 4.2 Team Aggregate Root / 团队聚合根
- **Properties**: `tenantId` (GUID), `companyName`, `logo`, `quota`.
- **Methods**: `AllocateQuota`, `ConsumeQuota`, `ChangePlan`.

### 4.3 User Use Cases / 用户用例
- **User**: `Register`, `UpdateUserProfile`, `UploadAvatar`, `ChangePassword`.
- **Admin**: `BanUser`, `AssignUserToTenant`.
- **Tenant**: (To be defined based on requirements).

## 5. AI Coding Rules & Constraints / AI 编码强制规范

1. **DDD Strictness / DDD 严格性**: 
   - **[EN]** `Domain` layer must have ZERO dependencies on `Infrastructure`. Modify aggregate state ONLY through aggregate root methods, never set properties directly from outside.
   - **[CN]** `Domain` 层绝对不能依赖 `Infrastructure`。只能通过聚合根的方法修改状态，严禁外部直接 Set 属性。
2. **CQRS & Mediator**:
   - **[EN]** Separate Queries and Commands. All write operations must dispatch via `IScopedMediator`.
   - **[CN]** 读写分离。所有写操作必须通过 `IScopedMediator` 派发。
3. **Database Isolation / 数据库隔离**:
   - **[EN]** Each microservice has its own PostgreSQL instance/schema. Cross-database JOINs are strictly forbidden.
   - **[CN]** 每个微服务拥有独立的 PostgreSQL 实例/Schema，严禁跨库 JOIN 查询。
4. **Micro-frontend Isolation / 微前端隔离**:
   - **[EN]** Sub-apps must be fully decoupled. Do not import sub-app code into the main app. Use `packages/contracts` for shared types and `packages/design-system` for shared UI.
   - **[CN]** 子应用必须完全解耦。严禁在主应用导入子应用代码。共享类型使用 `packages/contracts`，共享 UI 使用 `packages/design-system`。
5. **Authentication Handling / 认证处理**:
   - **[EN]** Frontend must rely on the shared global store (`globalStore` from `@agent/app-state`) for auth state. Requests must use `api-client`. Backend must validate Keycloak tokens at the Gateway layer.
   - **[CN]** 前端必须依赖共享全局 Store（`@agent/app-state` 的 `globalStore`）获取鉴权状态，不使用任何 `qiankun` 运行时上下文。请求必须使用 `api-client`。后端必须在网关层校验 Keycloak Token。
6. **Event-Driven Consistency / 事件驱动一致性**:
   - **[EN]** Any cross-service state change must use RabbitMQ with the Outbox pattern. Implement Saga for distributed transactions (e.g., `ConsumeQuota` + `CreateAgent`).
   - **[CN]** 任何跨服务的状态变更必须使用 RabbitMQ 结合 Outbox 模式。分布式事务（如 `扣减配额` + `创建Agent`）必须实现 Saga 模式。
7. **Micro-frontend State Management / 微前端状态管理强制规范**:
   - **[EN]** In `@module-federation/vite`, `vue` and `pinia` must always be set to `singleton: true`. Each micro-app's domain stores remain isolated within that app. Global state (Auth User, Theme, Locale) is defined once in the shared package `@agent/app-state` and initialized by `host-app`; the package is a federation singleton so all apps share one Pinia runtime. Remote apps import the `globalStore` instance from `@agent/app-state` and are strictly forbidden from importing `host_app/*` federated ids.
   - **[CN]** 在 `@module-federation/vite` 配置中，必须将 `vue` 和 `pinia` 设为 `singleton: true`。各微应用内部业务 Store 天然隔离；登录用户信息、主题、语言等全局状态在共享包 `@agent/app-state` 中定义一次、由宿主应用（`host-app`）初始化，该包为联邦单例，各应用共享同一个 Pinia 运行时。远程应用从 `@agent/app-state` 导入 `globalStore` 实例，严禁导入 `host_app/*` 这类联邦模块名。
8. **Frontend Linting & Composable Side-Effect Isolation / 前端规范与副作用隔离**:
   - **[EN]** Enforced via root `oxlint` (`.oxlintrc.json`). Vue components (`.vue`) and view files are strictly forbidden from directly calling `fetch`, `XMLHttpRequest`, `WebSocket`, `EventSource`, `localStorage`, or `sessionStorage`. All network requests and I/O side effects must be encapsulated inside `src/composables/use*.ts` or unified client packages.
   - **[CN]** 通过根目录 `oxlint`（`.oxlintrc.json`）强约束：Vue 组件（`.vue`）与视图层严禁直接出现 `fetch`、`XMLHttpRequest`、`WebSocket`、`EventSource`、`localStorage` 等调用，所有异步请求与副作用必须强约束进 `src/composables/use*.ts` 或统一客户端包中实现。
9. **Environment Configuration / 环境变量集中管理**:
   - **[EN]** All frontend env vars live in `apps/host-app/.env.development` and `.env.production`; `dev` and `prod` must declare the identical key set. Read them through Vite `envDir` (never `process.env`), keep ports and origins derived from env instead of duplicated in `vite.config.ts` or `package.json` scripts.
   - **[CN]** 前端全部环境变量集中在 `apps/host-app/.env.development` 与 `.env.production`，两者 key 集合必须一致。统一通过 Vite `envDir` 读取（禁止 `process.env`），端口与地址由 env 派生，不得在 `vite.config.ts` 或 `package.json` 脚本里重复硬编码。

10. **Client Tool Result Idempotency / 客户端工具回填必须幂等**:
   - **[EN]** `SubmitToolResult` must return `bool` and never throw for an unknown `callId`. A late result is a normal race, not a protocol violation: the turn may already have been cancelled, timed out, or bound to a previous `ConnectionId` because SignalR reconnects issue a new id and `Unregister` has already failed the pending calls. Throwing turns that race into a user-visible fault while the caller has nothing to do about it. The backend logs a warning (with connection id and call id) for diagnosis; the frontend treats `false` as "result discarded" and keeps the turn's own outcome.
   - **[CN]** `SubmitToolResult` 必须返回 `bool`，遇到未知 `callId` 时**不得抛异常**。晚到的结果是正常竞态而不是协议错误：这一轮可能已被取消、超时，或因为 SignalR 重连换了 `ConnectionId`（旧连接的 `Unregister` 已经把 pending 全部置为失败）。抛出异常会把一次正常竞态升级成用户可见故障，而调用方本来也无事可做。后端记 warning（带连接 id 与 call id）用于排查；前端把 `false` 当作「结果被丢弃」，以本轮自身的结束状态为准。

## 6. Code Generation Template / 代码生成模板要求
When generating C# backend code, always include:
1. The Entity/Aggregate Root.
2. The corresponding Command/Query and Handler.
3. The FluentValidation validator.
4. xUnit tests mocking `IScopedMediator` or DB contexts.
When generating frontend code, always:
1. Use functional components and hooks.
2. Put shared types in `packages/contracts`.