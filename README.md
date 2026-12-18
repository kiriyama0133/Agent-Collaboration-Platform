<div align="center">

<img src="./icon/icon.png" width="88" height="88" alt="Agent Workspace Logo" />

# Agent Workspace (`AgentWebApplication`)

**基于 Module Federation 微前端、Electron 桌面壳与 Microsoft Agent Framework (.NET 10) 打造的本地优先 AI Agent 协作工作台**

[![Vue 3](https://img.shields.io/badge/Vue-3.5-42b883?logo=vue.js&logoColor=white)](https://vuejs.org/)
[![TypeScript](https://img.shields.io/badge/TypeScript-5.7-3178c6?logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![Module Federation](https://img.shields.io/badge/Module%20Federation-Vite-646cff?logo=vite&logoColor=white)](https://module-federation.io/)
[![Electron](https://img.shields.io/badge/Electron-44-47848f?logo=electron&logoColor=white)](https://www.electronjs.org/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0%20MAF-512bd4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![SQLite](https://img.shields.io/badge/SQLite-Local--First-003b57?logo=sqlite&logoColor=white)](https://www.sqlite.org/)

</div>

---

## 界面预览

### AI 聊天中心（`remote-Chat`）
通用多轮流式 AI 对话微应用，支持多模态图片粘贴/上传、思考过程与并行工具调用轨迹展示（`AgentTrace`）、节点级虚拟化 Markdown + KaTeX 数学公式渲染、会话置顶与独立 Native MCP 扩展。

### Agent 编程工作区（`remote-Agent`）
面向工程研发的 AI 协作工作区：集成双端文件树（右键菜单 + 原生拖拽移动）、Monaco 多标签编辑器、顶部面包屑与文件快捷搜索栏、本机实时流式 Shell 终端、**Agent / Plan 双模式**（Human-in-the-Loop 审批 + 自定义补充指令），并**默认预置官方 WebMCP DevTools** 辅助 Web 应用运行态联调与视觉验证。

### OpenPencil 设计工作台（`remote-Design`）
基于 Skia / CanvasKit 的矢量画布微应用：支持多页面管理、Auto Layout、组件母版/实例复用、离线内置 `@iconify-json/guidance` 图标检索插入、原生 `.fig` 磁盘持久化，以及右侧可拖拽分栏的 `Design / </> SVG / AI Design Agent`（支持 `@` 引用图层与结构化色板/方案卡片），并通过同进程能力注册表与 `openpencil-plugin` 向 `remote-Agent` 无缝交付设计稿上下文。

![Agent 协作工作区](./icon/md-2.png)

---

## 核心特性

- **动态可插拔微前端 + 桌面端同源架构**
  - 基于 `@module-federation/vite` 与 `@kiriyama-agent/remote-sdk`，将 `remote-Chat`、`remote-Agent`、`remote-Design`、`remote-Tools` 解耦为独立微应用，由 `host-app` 统一提供合并式顶部菜单栏/Dock 插槽、`<KeepAlive>` 跨页保活、导航栏实时任务状态徽章与后台完成 Toast 提醒。
  - 支持将 `.zip` 微应用包拖入工作台**动态安装、OTA 升级与一键回滚**，并具备受控的 `HostPrivilegedBridge` 一次性认领隔离机制。
- **按微应用隔离的 Microsoft Agent Framework (.NET 10 N-API) 原生运行时**
  - 彻底无后端集群：`Maf.Chat`、`Maf.Agent`、`Maf.Design` 分别编译为独立 .NET 10 程序集，通过 `Microsoft.JavaScript.NodeApi`（`node-api-dotnet`）按需加载进 Electron 主进程，各自拥有独立 SQLite 数据库（`<userData>/Maf.<App>/maf.db`）。
  - 基于 `Microsoft.Agents.AI`（`ChatClientAgent`）与 `Microsoft.Agents.AI.Workflows`（`WorkflowBuilder` + `RequestPort`）实现**并行工具调用回传**、**Plan 模式只读探索与人工审批工作流**、以及**多模态图片字节直传**（用户附图、客户端截图、MCP 截图统一解码为 `DataContent`）。
- **工具 + UI 插槽一体化插件体系（`@kiriyama-agent/plugin-tool`）**
  - 插件同时具备 **LLM 工具/Skill 注入能力** 与 **跨微应用 UI 插槽扩展能力**（`uiExtensions`），`kiriyama-pack-plugin` 内置 `@vue/compiler-sfc` 支持直接编写 `.vue` 单文件组件（如向 `remote-Agent` 输入框底部注入 OpenPencil 画布选择器）。
  - `runtime: 'node'` 插件工具在桌面主进程独立 `worker_threads`（`pluginWorker.ts`）中隔离执行；跨微应用同进程能力交互通过标准化的 `registerRemoteCapability` / `useCapability` 响应式消费并随生命周期自动回收。
- **微应用专属 Native MCP 与开箱即用的 WebMCP**
  - 每个微应用的 C# Native 模块独立持久化并管理各自的 Stdio / Streamable HTTP / SSE MCP 连接池（Windows 下自动兼容 `npx` 等 `.cmd` 启动脚本）。
  - `remote-Agent` 默认预置启用 **`WebMCP DevTools`**（`chrome-devtools-mcp@latest` + WebMCP 特性开关），开箱提供 42 个浏览器导航、DOM/CSS/控制台/网络诊断、实时截图与页面内 `navigator.modelContext` WebMCP 工具调用能力；`host-app` 开发态亦内置 `/__webmcp/mcp` 宿主诊断端点。
- **双端文件系统与高性能渲染优化**
  - 业务代码仅依赖 `@agent/fs` 端口：浏览器端落入 OPFS 沙箱，桌面端无缝切换至本机目录（`@agent/fs-node`）。
  - 对话流采用零强制重排 `VirtualList`（`borderBoxSize` + 单帧高度合并 + CSS `contain`）、节点虚拟化 `MarkdownRender` 与 `blob:` LRU 图片管理，长会话持续输出依旧流畅低内存。

---

## 快速开始

### 环境要求
- **Node.js** `>= 20`（推荐 Node 22+）& **pnpm** `10.x`
- **.NET SDK** `10.0`（用于编译各微应用的 `native/Maf.*.csproj` N-API 模块与运行 xUnit 测试）

### 1. 安装依赖
```bash
pnpm install
```

### 2. 编译全部微应用原生运行时（N-API）
```bash
pnpm build:native
# 运行 .NET 单元测试验证：
dotnet test Platform.slnx -c Release
```

### 3. 启动开发环境
```bash
# 启动宿主 + 工具中心 + Electron 桌面壳（推荐）
pnpm dev:desktop

# 按需在独立终端启动各业务微前端的开发服务器（或直接打包 .zip 拖入桌面端安装）
pnpm dev:chat
pnpm dev:agent
pnpm dev:design
```

### 4. 常用构建与检查命令
```bash
pnpm lint               # Oxlint 全量静态检查（0 warning 门禁）
pnpm typecheck:fe       # 全工作区 TypeScript / vue-tsc 类型检查
pnpm pack:remotes       # 编译 C# Native 并打包 remote-chat / remote-agent / remote-design (.dist/*.zip)
pnpm build:fe           # 构建 Web 生产产物（remote-tools + host-app）
pnpm build:desktop      # 构建桌面端托管前端产物
pnpm --filter desktop build  # 类型检查并使用 electron-vite 构建 Electron 主进程/预加载/渲染层
```

---

## 目录结构

```text
AgentWebApplication/
├── apps/
│   ├── host-app/               # 微前端宿主（:3000，顶部菜单+Dock、侧栏、<KeepAlive>、开发态 WebMCP）
│   ├── remote-Chat/            # 通用对话微应用（:3001）+ native/Maf.Chat (.NET 10 N-API)
│   ├── remote-Agent/           # Agent 编程工作区（:3002）+ native/Maf.Agent (.NET 10 N-API，预置 WebMCP)
│   ├── remote-Tools/           # 微应用与插件管理中心（:3003，拖拽安装 / OTA / 配置 / 启停）
│   ├── remote-Design/          # OpenPencil 设计工作台（:3004）+ native/Maf.Design (.NET 10 N-API)
│   ├── desktop/                # Electron 桌面壳（主进程 IPC、N-API 宿主、worker_threads 插件沙箱、SQLite）
│   └── packages/               # 内部共享包
│       ├── design-system/      # Ark UI + Tailwind v4 组件库、VirtualList、AgentTrace、MarkdownRender
│       ├── remote-sdk/         # 微应用开发与打包 SDK（kiriyama-pack-remote、MafClient、McpSettingsPanel、能力注册表）
│       ├── plugin-tool/        # 一体化插件 SDK（kiriyama-pack-plugin、Zod 工具、Vue SFC 插槽编译、useCapability）
│       ├── openpencil-ui/      # OpenPencil Skia 画布引擎、渲染器与组件原语
│       ├── app-state/          # 全局唯一 Pinia 实例与 globalStore 单例
│       ├── locales/            # vue-i18n 多语言单例（zh-CN / en）
│       ├── platform/           # 平台能力判定、IPC/MafBridge 契约与设置边界校验
│       ├── fs/                 # 文件系统端口抽象与浏览器 OPFS 实现
│       ├── fs-node/            # 桌面端本机目录后端与流式 Shell/SSH 执行器
│       ├── tools/              # 前端跨应用 ToolRegistry 单例与权限过滤
│       ├── tool-snapdom/       # 基于 SnapDOM 的页面/选择器按需截图工具插件
│       └── api-client/         # 遗留类型兼容层（新业务统一走 remote-sdk MafClient）
├── tools/                      # 独立插件源码与可拖拽安装的打包产物 (.dist/*.zip)
│   ├── openpencil-plugin/      # OpenPencil 设计工具集 + Agent 输入框画布引用 SFC 扩展
│   └── snapdom-screenshot-plugin/ # 页面截图独立插件包
├── templates/
│   └── remote-vue-template/    # 新增动态微应用脚手架模板
├── Platform.slnx               # .NET 10 解决方案（Maf.Chat / Maf.Agent / Maf.Design 及其 xUnit 测试工程）
└── AGENTS.md                   # 架构约束与 AI 协作编码规范
```

---

## 架构关系总览

```mermaid
flowchart TB
  subgraph Electron["Electron 桌面端 (apps/desktop)"]
    Main["Main Process<br/>IPC / SQLite (agent.db) / OTA / Shell"]
    Worker["pluginWorker (worker_threads)<br/>Node 插件隔离执行"]
    NativeHost["NativeModuleHost (node-api-dotnet)"]
    MafChat["Maf.Chat.dll<br/>ChatClientAgent + SQLite"]
    MafAgent["Maf.Agent.dll<br/>ChatClientAgent + Plan Workflow + WebMCP"]
    MafDesign["Maf.Design.dll<br/>Design Agent + Plan Workflow + SQLite"]
  end

  subgraph Renderer["Module Federation 渲染层 (apps/)"]
    Host["host-app (:3000)<br/>TitleBar Dock / KeepAlive / RemoteBoundary / Toaster"]
    Chat["remote-Chat (:3001)"]
    Agent["remote-Agent (:3002)"]
    Design["remote-Design (:3004)"]
    Tools["remote-Tools (:3003)"]
  end

  subgraph SDKs["核心共享包与插件生态 (apps/packages/ & tools/)"]
    RemoteSDK["@kiriyama-agent/remote-sdk<br/>宿主契约 / MafClient / CapabilityRegistry / McpSettingsPanel"]
    PluginSDK["@kiriyama-agent/plugin-tool<br/>Tools + Skills + Vue SFC UI Slots"]
    DS["@agent/design-system & @agent/app-state & @agent/locales"]
    FS["@agent/fs (OPFS) & @agent/fs-node (Node FS + Shell)"]
    OPPlugin["openpencil-plugin<br/>画布读写工具 + AgentCanvasPicker.vue"]
  end

  Host --> Chat
  Host --> Agent
  Host --> Design
  Host --> Tools

  Chat --> RemoteSDK
  Agent --> RemoteSDK
  Design --> RemoteSDK
  Tools --> PluginSDK
  RemoteSDK --> PluginSDK
  RemoteSDK --> DS

  Design -- "registerRemoteCapability('com.kiriyama.openpencil.bridge')" --> RemoteSDK
  OPPlugin -- "useCapability + UI Slot ('agent:composer:toolbar')" --> Agent
  OPPlugin --> PluginSDK

  Host -- "HostPrivilegedBridge (claimOnce)" --> Main
  Main --> Worker
  Main --> FS
  Main --> NativeHost
  NativeHost --> MafChat
  NativeHost --> MafAgent
  NativeHost --> MafDesign
```

---

## 核心模块职责速览

| 模块 / 包 | 路径 | 核心职责 |
| :--- | :--- | :--- |
| **`host-app`** | [apps/host-app](./apps/host-app) | 微前端外壳：顶部菜单与 Dock 容器、侧栏导航与实时任务徽章、`<KeepAlive>` + `RemoteBoundary` 视图挂载、特权桥一次性认领及开发态 `/__webmcp/mcp` 诊断端点。 |
| **`remote-Chat` + `Maf.Chat`** | [apps/remote-Chat](./apps/remote-Chat) | 通用 AI 对话微应用及其专属 .NET 10 原生模块，提供多模态聊天、搜索工具与独立 Native MCP 管理。 |
| **`remote-Agent` + `Maf.Agent`** | [apps/remote-Agent](./apps/remote-Agent) | AI 编程工作区及其专属 .NET 10 原生模块，支持项目级文件读写、流式终端、并行工具调用、Plan 审批工作流，默认预置官方 WebMCP DevTools。 |
| **`remote-Design` + `Maf.Design`** | [apps/remote-Design](./apps/remote-Design) | OpenPencil 矢量设计工作台及其专属 .NET 10 原生模块，内置离线 `@iconify-json/guidance` 图标库、`.fig` 持久化并通过能力注册表向外暴露 `OpenPencilBridge`。 |
| **`remote-Tools`** | [apps/remote-Tools](./apps/remote-Tools) | 微应用与插件中心：支持拖拽 `.zip` 安装微应用与插件（含毛玻璃安装忙碌遮罩）、OTA 升级/回滚、依赖校验与插件参数配置。 |
| **`desktop`** | [apps/desktop](./apps/desktop) | Electron 44 主进程与预加载层：维护 `agent.db`、`NativeModuleHost`（放行 `Settings` / `Conversations` / `Chat` / `Mcp` / `Diagnostics` 业务命名空间）、`pluginWorker` 线程沙箱与微应用本地静态资源服务。 |
| **`@kiriyama-agent/remote-sdk`** | [apps/packages/remote-sdk](./apps/packages/remote-sdk) | 微应用 SDK：提供 `defineRemoteApp`、`kiriyama-pack-remote`、`createMafClient`、`McpSettingsPanel`（支持预设一键接入）、`createRemoteTaskReporter` 与同进程 `useCapability`。 |
| **`@kiriyama-agent/plugin-tool`** | [apps/packages/plugin-tool](./apps/packages/plugin-tool) | 一体化插件 SDK：提供 `definePlugin`、`defineTool`、二维权限（`platforms` × `appIds`）、`uiExtensions` 插槽挂载，以及支持 `.vue` SFC 编译的 `kiriyama-pack-plugin`。 |
| **`@agent/design-system`** | [apps/packages/design-system](./apps/packages/design-system) | 统一设计系统（Ark UI + Tailwind v4）：提供 `VirtualList`、`MarkdownRender`、`AgentTrace`、`SplitPane`、`FileTree`、`Toaster` 及按需异步加载的 `@agent/design-system/diff-view`。 |

---

## 更多文档

- 架构强约束与 AI 协作开发规范请参阅 [AGENTS.md](./AGENTS.md)。
- 微应用打包与接入细则请参阅 [apps/packages/remote-sdk/AGENTS.md](./apps/packages/remote-sdk/AGENTS.md)。
