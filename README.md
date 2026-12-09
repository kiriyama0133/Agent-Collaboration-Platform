<div align="center">

<img src="./icon/icon.png" width="88" height="88" alt="Agent Workspace Logo" />

# Agent Workspace (`AgentWebApplication`)

**基于微前端、Electron 桌面端与 .NET 整洁架构打造的 AI Agent 协作与工作流平台**

[![Vue 3](https://img.shields.io/badge/Vue-3.5-42b883?logo=vue.js&logoColor=white)](https://vuejs.org/)
[![TypeScript](https://img.shields.io/badge/TypeScript-5.7-3178c6?logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![Module Federation](https://img.shields.io/badge/Module%20Federation-Vite-646cff?logo=vite&logoColor=white)](https://module-federation.io/)
[![Electron](https://img.shields.io/badge/Electron-Desktop-47848f?logo=electron&logoColor=white)](https://www.electronjs.org/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512bd4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Drizzle ORM](https://img.shields.io/badge/Drizzle-SQLite3-c5f74f?logo=sqlite&logoColor=black)](https://orm.drizzle.team/)

</div>

---

## TODO List

- [ ] **YARP API 网关**：网关统一路由转发、限流与并发控制待实现
- [ ] **统一身份认证平台与用户管理服务**：OIDC / SSO 认证鉴权与 `UserServer` 用户/租户/配额管理服务待实现
- [x] **文件浏览器右键菜单组件**：基于 Ark UI `Menu.ContextTrigger` 实现文件树右键上下文菜单（复制、粘贴、重命名、删除）

---

## 界面预览

### AI 聊天中心（`remote-Chat`）
支持 SignalR 流式对话、思考过程与工具轨迹折叠展示（`AgentTrace`）、Markdown 富文本、LaTeX/KaTeX 数学公式渲染、会话置顶与多语言切换。

### Agent 协作工作区（`remote-Agent`）
集成本地/OPFS 文件树、Monaco 多标签代码编辑器、可拖拽分栏的多模态 AI 助手（支持 `@` 文件引用、图片粘贴、页面截图回传、文件读写工具）以及桌面端本机 Shell 终端。

![Agent 协作工作区](./icon/md-2.png)

---

## 核心特性

- **微前端 + 桌面端同源架构**：基于 `@module-federation/vite` 将 `Chat`、`Agent`、`Tools` 拆分为独立微应用，由 `host-app` 统一路由与全局状态；同一套前端产物同时运行于 Web 浏览器与 Electron 桌面壳。
- **双端文件系统抽象**：业务层仅依赖 `@agent/fs` 契约——浏览器端自动落入 OPFS 沙箱存储，桌面端无缝切换至本机真实目录（`@agent/fs-node`），调用方零改动。
- **插件化工具与 MCP 生态**：
  - 提供 `@kiriyama-agent/tool-sdk` 强类型 Zod 工具开发契约（如 `@agent/tool-snapdom` 截图插件）。
  - 桌面端内置 SQLite3（`node:sqlite` + Drizzle ORM）管理已安装插件清单，工具中心支持**拖拽 `.zip` 或插件文件夹一键安装**与二次确认卸载。
  - 后端支持按轮次透传的临时 MCP 配置（不落后端库、服务端内存缓存复用）以及 `plugins/mcp/*.dll` 动态插件加载机制。
- **DDD + 整洁架构后端**：`MafService` 遵循 `WebApi / Worker / Application / Domain / Infrastructure / Contracts` 严格分层，读写分离（EF Core + Dapper + Gridify），并由 `.NET Aspire` 统一编排与观测。

---

## 快速开始

### 环境要求
- **Node.js** `>= 20` & **pnpm** `10.x`
- **.NET SDK** `10.0`
- **PostgreSQL**（或通过 `.NET Aspire` 自动拉起容器）

### 1. 安装前端依赖
```bash
pnpm install
```

### 2. 启动后端服务
可通过 `.NET Aspire AppHost` 一键编排，或直接运行 `MafService`：
```bash
# 方式 A：通过 Aspire 启动完整后端栈
dotnet run --project AppHost/Agent/Agent.AppHost

# 方式 B：单独启动 MafService
dotnet run --project packages/MafService/MafService/src/WebApi
```

### 3. 启动前端 / 桌面端
```bash
# 仅启动 Web 微前端（host-app + remote-Tools 的 dev server）
pnpm dev

# 构建前端产物并启动 Avalonia 桌面外壳（产物 → wwwroot → 本地静态服务）
pnpm dev:desktop
```

桌面端不是「外壳连 dev server」的模式：`pnpm dev:desktop` 先跑
`vite build --mode desktop`，把产物同步到 `apps/desktop-avalonia/wwwroot`，
外壳再以本地 http origin 把它提供给 WebView。开发期调试界面请用 `pnpm dev` 在浏览器里改。

### 4. 常用命令
```bash
pnpm run lint           # Oxlint 全量静态检查（0 warning 门禁）
pnpm run typecheck:fe   # 前端全部工作区 TypeScript / vue-tsc 类型检查
pnpm run build:fe       # 构建 Web 生产产物
pnpm run build:desktop  # 构建桌面端产物并同步到 Avalonia 的 wwwroot（不启动外壳）
pnpm run new:service    # 脚手架：新增后端微服务
```

---

## 目录结构

```text
AgentWebApplication/
├── AppHost/                    # .NET Aspire 编排与 ServiceDefaults
├── apps/                       # 前端 Monorepo（微前端 + 桌面壳 + 前端共享包）
│   ├── host-app/               # 宿主应用（端口 3000，路由 / 侧栏 / 全局状态 / 设置）
│   ├── remote-Chat/            # 对话微前端（端口 3001）
│   ├── remote-Agent/           # Agent 协作工作区微前端（端口 3002）
│   ├── remote-Tools/           # 工具与 MCP 插件中心微前端（端口 3003）
│   ├── desktop/                # Electron 桌面壳（IPC / SQLite3 + Drizzle / 本机 Shell）
│   └── packages/               # 前端内部共享包（10 个包，详见下方关系图与说明）
├── packages/                   # 后端微服务与调试工具
│   ├── MafService/             # AI Agent 与会话核心微服务（DDD + 整洁架构）
│   └── DevUI/                  # 开发辅助 UI 服务
├── snapdom-screenshot-plugin/  # 可直接拖拽安装的测试插件包示例
├── icon/                       # 应用图标与 README 截图资源
├── docs/                       # 架构与设计文档
├── scripts/                    # 自动化脚本（如新增微服务、重加载解决方案）
└── AGENTS.md                   # AI 编码规范与架构约束指南
```

---

## Packages 架构关系与作用详解

### 依赖关系总览

```mermaid
flowchart TB
  subgraph Shell["运行宿主与微前端 (apps/)"]
    Desktop["desktop<br/>Electron 主进程 + SQLite3/Drizzle"]
    Host["host-app<br/>宿主应用 (:3000)"]
    Chat["remote-Chat<br/>聊天中心 (:3001)"]
    Agent["remote-Agent<br/>Agent 工作区 (:3002)"]
    Tools["remote-Tools<br/>工具中心 (:3003)"]
  end

  subgraph UIBase["UI、状态与通信层 (apps/packages/)"]
    DS["@agent/design-system<br/>组件库 / 主题 / Markdown / Toast"]
    State["@agent/app-state<br/>Pinia 单例与全局状态"]
    Locales["@agent/locales<br/>vue-i18n 多语言单例"]
    Api["@agent/api-client<br/>SignalR Hub 协议与 DTO"]
    Platform["@agent/platform<br/>平台能力判定与桌面桥契约"]
  end

  subgraph Runtime["文件系统与工具插件层 (apps/packages/)"]
    FS["@agent/fs<br/>文件系统端口 + OPFS 实现"]
    FSNode["@agent/fs-node<br/>Node 原生目录与 Shell 执行"]
    ToolCore["@agent/tools<br/>工具注册表与 MCP 契约"]
    ToolSDK["@kiriyama-agent/tool-sdk<br/>第三方插件 Zod 开发 SDK"]
    SnapDOM["@agent/tool-snapdom<br/>SnapDOM 截图插件"]
  end

  subgraph Backend["后端服务层 (packages/ & AppHost/)"]
    Aspire["AppHost/Agent<br/>Aspire 编排与可观测性"]
    Maf["packages/MafService<br/>会话 / Agent 回合 / MCP 插件"]
    DevUI["packages/DevUI<br/>本地调试界面"]
  end

  Desktop --> Host
  Desktop --> FSNode
  Desktop --> Platform
  Desktop --> ToolSDK

  Host --> Chat
  Host --> Agent
  Host --> Tools
  Host --> DS
  Host --> State
  Host --> Locales
  Host --> Api
  Host --> Platform

  Chat --> DS
  Chat --> State
  Chat --> Locales
  Chat --> Api

  Agent --> DS
  Agent --> State
  Agent --> Locales
  Agent --> Api
  Agent --> Platform
  Agent --> FS
  Agent --> ToolCore
  Agent --> SnapDOM

  Tools --> DS
  Tools --> Locales
  Tools --> Api
  Tools --> Platform
  Tools --> ToolCore
  Tools --> ToolSDK
  Tools --> SnapDOM

  FSNode --> FS
  FSNode --> Platform
  SnapDOM --> ToolSDK
  ToolCore --> ToolSDK
  Api -. SignalR / HTTP .-> Maf
  Aspire --> Maf
  Aspire --> DevUI
```

---

### 1. 前端应用与桌面壳（`apps/`）

| 应用 | 目录 | 职责说明 |
| :--- | :--- | :--- |
| **host-app** | [apps/host-app](./apps/host-app) | 微前端宿主（`:3000`），负责全局导航、侧边栏、主题/语言设置、统一 `<Toaster />`、通过 `RemoteBoundary` 挂载各远程微应用并生成全量 Tailwind 样式。 |
| **remote-Chat** | [apps/remote-Chat](./apps/remote-Chat) | 通用 AI 对话微前端（`:3001`），基于 `DEFAULT_AGENT_ID` 隔离会话，提供虚拟滚动消息流、Markdown/KaTeX 渲染与 `AgentTrace` 轨迹展示。 |
| **remote-Agent** | [apps/remote-Agent](./apps/remote-Agent) | Agent 编程协作工作区（`:3002`），按项目 ID 隔离会话，集成文件树、Monaco 编辑器、多模态图片附件、`@` 文件引用、前端代理工具及桌面端终端抽屉。 |
| **remote-Tools** | [apps/remote-Tools](./apps/remote-Tools) | 工具与插件中心（`:3003`），支持拖拽 `.zip` / 文件夹安装自有插件、可视化配置表单、启用开关、二次确认卸载，以及后端 MCP 扩展管理。 |
| **desktop** | [apps/desktop](./apps/desktop) | Electron 桌面外壳，通过 `preload` 暴露 `window.agentBridge`，使用 Electron 内置 `node:sqlite` + Drizzle ORM 持久化项目、本机设置、MCP 配置与工具插件清单。 |

---

### 2. 前端共享包（`apps/packages/`）

| 包名 | 目录 | 核心作用 | 主要依赖 / 被谁使用 |
| :--- | :--- | :--- | :--- |
| **`@agent/design-system`** | [apps/packages/design-system](./apps/packages/design-system) | 统一设计系统，基于 `@ark-ui/vue` + Tailwind CSS v4 + Material Design 3 令牌封装 `Button`、`Accordion`、`Switch`、`NumberInput`、`Drawer`、`VirtualList`、`SplitPane`、`FileTree`、`TitleBar`、`Toaster`、`AgentTrace` 与 `MarkdownRender`（含 KaTeX）。 | 被所有微前端与宿主共享；`toaster` 通过 `globalThis` 单例跨 origin 互通。 |
| **`@agent/app-state`** | [apps/packages/app-state](./apps/packages/app-state) | 导出全局唯一的 Pinia 实例与 `globalStore`（用户信息、主题、语言、字号），在 Module Federation 中声明为 `singleton: true`。 | 由 `host-app` 初始化，供各远程微前端只读/响应消费。 |
| **`@agent/locales`** | [apps/packages/locales](./apps/packages/locales) | 国际化单一数据源，导出 `vue-i18n` 单例及 `zh-CN` / `en` 完整词条，声明为联邦 `singleton: true`。 | 被 `host-app` 与所有 `remote-*` 应用共同消费。 |
| **`@agent/platform`** | [apps/packages/platform](./apps/packages/platform) | 运行平台能力判定（`web` vs `desktop`）以及桌面桥接契约定义（`DesktopWindowControls`、`SettingsBridge`、`ShellTransport`、`PluginsBridge`）。业务层只查能力，不猜平台。 | 被 `desktop`、`host-app`、`remote-Agent`、`remote-Tools`、`@agent/fs-node` 使用。 |
| **`@agent/api-client`** | [apps/packages/api-client](./apps/packages/api-client) | 封装与后端 `MafService` 的 SignalR Hub（`/hubs/conversations`、`/hubs/ai`）通信协议、流式事件类型、客户端工具回调、MCP 插件查询与错误解析。 | 被 `host-app`、`remote-Chat`、`remote-Agent`、`remote-Tools` 使用。 |
| **`@agent/fs`** | [apps/packages/fs](./apps/packages/fs) | 文件系统端口抽象（`FileSystem`、`FileSystemBackend`、`ProjectStore`）与浏览器端 OPFS 实现（`@agent/fs/opfs`），保证多项目目录严格隔离。 | 被 `remote-Agent` 与 `@agent/fs-node` 使用；UI 层不直接碰具体实现。 |
| **`@agent/fs-node`** | [apps/packages/fs-node](./apps/packages/fs-node) | 桌面端 Node.js 原生文件系统后端与本机 Shell/SSH 命令执行器（`handleFsRequest`、`handleShellRequest`），实现 `@agent/fs` 与 `@agent/platform` 契约。 | 仅由 `apps/desktop` 主进程使用。 |
| **`@agent/tools`** | [apps/packages/tools](./apps/packages/tools) | 前端工具注册中心（`ToolRegistry` 单例）与 MCP 配置 Zod 校验模型（`McpServerRecord`、`validateMcpServerConfig`），负责将前端工具声明透传给后端模型。 | 在联邦中为 `singleton: true`，由 `remote-Agent` 与 `remote-Tools` 共享。 |
| **`@kiriyama-agent/tool-sdk`** | [apps/packages/tool-sdk](./apps/packages/tool-sdk) | 面向自有/第三方工具开发者的独立 SDK，提供 `defineTool`、`definePlugin`、`pluginManifestSchema`（`manifest.json` Zod 校验）、JSON Schema 自动推导与 `createStderrLogger`。 | 被 `desktop`（安装校验）、`remote-Tools`、`@agent/tool-snapdom` 及外部插件使用。 |
| **`@agent/tool-snapdom`** | [apps/packages/tool-snapdom](./apps/packages/tool-snapdom) | 基于 `@zumer/snapdom` 与 `@kiriyama-agent/tool-sdk` 实现的浏览器页面/元素截图工具插件，支持按需懒加载并返回多模态 JPEG 图像。 | 被 `remote-Agent` 与 `remote-Tools` 引用；同时在根目录提供可拖拽测试包 `snapdom-screenshot-plugin/`。 |

---

### 3. 后端服务与编排（`packages/` & `AppHost/`）

| 模块 | 路径 | 职责与分层关系 |
| :--- | :--- | :--- |
| **`AppHost/Agent`** | [AppHost/Agent](./AppHost/Agent) | `.NET Aspire` 编排入口（`Agent.AppHost`）与公共默认配置（`Agent.ServiceDefaults`，统一 OpenTelemetry 链路追踪、健康检查与服务发现）。 |
| **`MafService`** | [packages/MafService](./packages/MafService) | 核心 AI Agent 与会话微服务，严格遵循整洁架构：<br/>• `Domain`：会话聚合根与领域规则<br/>• `Application`：用例、`ChatTurnRunner` 回合编排、`TurnPolicy / TurnStreamReader / ToolCallExecutor`、MCP 插件接口<br/>• `Infrastructure`：PostgreSQL（EF Core + Dapper + Gridify）、MassTransit/RabbitMQ Outbox、`McpPluginLoader` 动态 DLL 加载器与 `CachedMcpToolResolver`<br/>• `WebApi`：`ConversationHub` & `AiProviderHub` SignalR 入口（支持 24 MB 多模态图片帧）<br/>• `Worker`：后台异步消费与通知任务<br/>• `Contracts`：跨服务契约<br/>• `Plugins/MafService.Mcp.AlibabaBailian`：独立编译的阿里云百炼 MCP 插件（构建/发布自动拷贝至 `plugins/mcp/`）<br/>• `UnitTests / IntegrationTests / AcceptanceTests`：多层级自动化测试 |
| **`DevUI`** | [packages/DevUI](./packages/DevUI) | 开发期辅助调试界面，配合 Aspire 与后端服务联调使用。 |

---

## 更多文档

- 架构约束与 AI 协作开发规范请参阅 [AGENTS.md](./AGENTS.md)。
- 其他设计文档位于 [docs/](./docs)。
