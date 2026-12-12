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

- [ ] **Chat / Agent 切到进程内运行时**：`useChatSession` / `agentSession` 仍走 `@agent/api-client` 的 HTTP + SignalR 路径，尚未收敛到 `ipc.maf`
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
  - MCP 暂未接入：`Chat.registerTools` 先把声明收在本进程，等真正需要时再接。
- **本地优先的 Agent 运行时**：会话、回合与客户端工具在 `apps/packages/maf`（C# / .NET 10）里实现，经 `Microsoft.JavaScript.NodeApi` 编成 N-API 模块加载进 Electron 主进程；库由模块自己开在 `<userData>/stores/maf.db`，桌面端只转发调用，不认识任何业务表。

---

## 快速开始

### 环境要求
- **Node.js** `>= 20` & **pnpm** `10.x`
- **.NET SDK** `10.0`（只用来编译 `apps/packages/maf` 这个 N-API 模块）

### 1. 安装依赖
```bash
pnpm install
```

### 2. 编译进程内运行时
```bash
dotnet build apps/packages/maf/Maf.csproj -c Release
```

### 3. 启动前端 / 桌面端
```bash
# 仅启动 Web 微前端（host-app + remote-Tools）
pnpm dev

# 同时启动微前端 + Electron 桌面壳
pnpm dev:desktop
```

### 4. 常用命令
```bash
pnpm run lint           # Oxlint 全量静态检查（0 warning 门禁）
pnpm run typecheck:fe   # 全部工作区 TypeScript / vue-tsc 类型检查
pnpm run build:fe       # 构建 Web 生产产物
pnpm run build:desktop  # 构建桌面端同源前端产物
```

---

## 目录结构

```text
AgentWebApplication/
├── apps/                       # Monorepo：微前端 + 桌面壳 + 共享包
│   ├── host-app/               # 宿主应用（3000，路由 / 侧栏 / 全局状态 / 设置）
│   ├── remote-Chat/            # 对话微前端（3001）
│   ├── remote-Agent/           # Agent 协作工作区微前端（3002）
│   ├── remote-Tools/           # 工具与插件中心微前端（3003）
│   ├── remote-Design/          # 画布设计微前端
│   ├── desktop/                # Electron 桌面壳（IPC / SQLite3 + Drizzle / 本机 Shell）
│   └── packages/               # 内部共享包
│       └── maf/                # C# 写的 Agent 运行时，编成 N-API 模块
├── tools/                      # 可直接拖拽安装的插件包示例与构建产物
├── templates/                  # 新增微应用用的模板
├── icon/                       # 应用图标与 README 截图资源
├── docs/                       # 架构与设计文档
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

  subgraph Native["进程内运行时 (apps/packages/maf)"]
    Maf["apps/packages/maf<br/>会话 / 回合 / 客户端工具 (N-API)"]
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
  Desktop --> Maf
  Api -. HTTP / SignalR（待切 maf） .-> Chat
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
| **`@agent/api-client`** | [apps/packages/api-client](./apps/packages/api-client) | 封装 SignalR Hub（`/hubs/conversations`、`/hubs/ai`）通信协议、流式事件类型、客户端工具回调、MCP 插件查询与错误解析。 | 被 `host-app`、`remote-Chat`、`remote-Agent`、`remote-Tools` 使用。 |
| **`@agent/fs`** | [apps/packages/fs](./apps/packages/fs) | 文件系统端口抽象（`FileSystem`、`FileSystemBackend`、`ProjectStore`）与浏览器端 OPFS 实现（`@agent/fs/opfs`），保证多项目目录严格隔离。 | 被 `remote-Agent` 与 `@agent/fs-node` 使用；UI 层不直接碰具体实现。 |
| **`@agent/fs-node`** | [apps/packages/fs-node](./apps/packages/fs-node) | 桌面端 Node.js 原生文件系统后端与本机 Shell/SSH 命令执行器（`handleFsRequest`、`handleShellRequest`），实现 `@agent/fs` 与 `@agent/platform` 契约。 | 仅由 `apps/desktop` 主进程使用。 |
| **`@agent/tools`** | [apps/packages/tools](./apps/packages/tools) | 前端工具注册中心（`ToolRegistry` 单例）与 MCP 配置 Zod 校验模型（`McpServerRecord`、`validateMcpServerConfig`），负责将前端工具声明透传给后端模型。 | 在联邦中为 `singleton: true`，由 `remote-Agent` 与 `remote-Tools` 共享。 |
| **`@kiriyama-agent/tool-sdk`** | [apps/packages/tool-sdk](./apps/packages/tool-sdk) | 面向自有/第三方工具开发者的独立 SDK，提供 `defineTool`、`definePlugin`、`pluginManifestSchema`（`manifest.json` Zod 校验）、JSON Schema 自动推导与 `createStderrLogger`。 | 被 `desktop`（安装校验）、`remote-Tools`、`@agent/tool-snapdom` 及外部插件使用。 |
| **`@agent/tool-snapdom`** | [apps/packages/tool-snapdom](./apps/packages/tool-snapdom) | 基于 `@zumer/snapdom` 与 `@kiriyama-agent/tool-sdk` 实现的浏览器页面/元素截图工具插件，支持按需懒加载并返回多模态 JPEG 图像。 | 被 `remote-Agent` 与 `remote-Tools` 引用；同时在根目录提供可拖拽测试包 `snapdom-screenshot-plugin/`。 |

---

### 3. 进程内 Agent 运行时（`apps/packages/maf`）

| 模块 | 路径 | 职责与分层关系 |
| :--- | :--- | :--- |
| **`maf`** | [apps/packages/maf](./apps/packages/maf) | C# / .NET 10 写的对话运行时，用 `Microsoft.JavaScript.NodeApi` 编成 N-API 模块，由 Electron 主进程按注册表加载。跨边界一律 JSON 字符串，导出 `Host` / `Settings` / `Conversations` / `Chat` / `Diagnostics`：<br/>• `Domain`：会话聚合根与领域规则<br/>• `Application`：用例、`ChatTurnRunner` 回合编排、`TurnPolicy / TurnStreamReader / ToolCallExecutor`<br/>• `Infrastructure`：手写 SQL 的仓储 + `SqliteStore`（库在 `<userData>/stores/maf.db`）<br/>• `Native`：N-API 边界，事件流是拉取式的（`Chat.next`），不回头看 JS 回调<br/>• `tests`：xUnit 单测 + `test/smoke.cjs` 端到端冒烟 |

---

## 更多文档

- 架构约束与 AI 协作开发规范请参阅 [AGENTS.md](./AGENTS.md)。
- 其他设计文档位于 [docs/](./docs)。
