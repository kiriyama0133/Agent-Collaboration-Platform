<div align="center">

<img src="./icon/icon.png" width="84" height="84" alt="Agent Workspace Logo" />

# Agent Workspace

**基于微前端、Electron 与 .NET 10 (MAF) 的本地优先 AI 协作工作台**

[![Vue 3](https://img.shields.io/badge/Vue-3.5-42b883?logo=vue.js&logoColor=white)](https://vuejs.org/)
[![TypeScript](https://img.shields.io/badge/TypeScript-5.7-3178c6?logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![Electron](https://img.shields.io/badge/Electron-44-47848f?logo=electron&logoColor=white)](https://www.electronjs.org/)
[![.NET 10](https://img.shields.io/badge/.NET-10.0%20MAF-512bd4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![SQLite](https://img.shields.io/badge/SQLite-Local--First-003b57?logo=sqlite&logoColor=white)](https://www.sqlite.org/)

</div>

---

## 架构设计

整个应用采用 **「前端微应用 + 进程内 .NET 原生运行时 + 可插拔扩展插件」** 三层设计，无需部署独立后端服务：

```mermaid
flowchart TB
  subgraph Host["Electron 桌面壳 + Host 外壳 (host-app)"]
    Shell["侧栏导航 / KeepAlive 保活 / 底部状态 Dock / Toast 通知"]
    NativeHost["N-API 宿主 (node-api-dotnet)"]
    Worker["插件隔离线程 (worker_threads)"]
  end

  subgraph Remotes["动态微应用 (Module Federation)"]
    Chat["Chat 对话"]
    Agent["Agent 工作区"]
    Design["OpenPencil 画布"]
    Rag["知识库 (RAG)"]
    Tools["工具中心"]
  end

  subgraph Native[".NET 10 原生模块 (Clean Architecture + MAF Workflow)"]
    MafChat["Maf.Chat"]
    MafAgent["Maf.Agent<br/>Agent / Plan / Study / Interview"]
    MafDesign["Maf.Design<br/>Stitch 分阶段设计流"]
    MafRag["Maf.Rag<br/>切片 / Ollama / 向量库"]
  end

  subgraph Plugins["跨应用插件生态"]
    P1["openpencil-plugin<br/>画布工具 + 选图 UI 插槽"]
    P2["rag-plugin<br/>知识库检索工具 + 开关插槽"]
    P3["snapdom-screenshot-plugin<br/>页面按需截图"]
  end

  Shell --> Remotes
  Remotes --> NativeHost
  NativeHost --> Native
  Plugins -. "工具 + Vue UI 插槽注入" .-> Remotes
  Plugins --> Worker
```

核心设计要点：
- **微应用热插拔**：每个功能模块都是独立微应用，可打包成 `.zip` 拖入「工具中心」直接安装、升级或回滚，彼此通过 `CapabilityRegistry` 解耦通信。
- **独立原生运行时**：每个微应用自带一个 `.NET 10` N-API 程序集和独立 SQLite 库，进程内直接调用，无常驻后端与端口冲突。
- **无状态 Workflow 执行器**：Native 层基于 Microsoft Agent Framework（MAF）按 `Abstractions → Application (Executors / Workflows / Services) → Infrastructure → Native` 分层，支持 Human-in-the-Loop 审批、按模式自定义上下文裁切与跨工作流复用执行器。
- **工具 + UI 一体化插件**：插件既可以给 AI 注册工具，也可以直接把 `.vue` 组件挂载到其他微应用的工具栏或底部状态栏。

---

## 微应用与功能

### 1. Chat 聊天（`remote-Chat`）
通用多轮流式 AI 对话，支持图片粘贴、联网搜索、思考与工具调用轨迹展示、右侧「提问目录」快速跳转、会话置顶以及独立 MCP 扩展，并可通过 `rag-plugin` 直接检索本地知识库。

![Chat 聊天](./icon/md-7.png)

### 2. Agent 工作区（`remote-Agent`）
面向工程研发的 AI 编程工作台，内置按需加载的文件树、Monaco 多标签编辑器、`Ctrl+K` 全局文件搜索与实时终端，并预置 **WebMCP DevTools** 辅助 Web 调试。支持 4 种工作流模式：
- **Agent**：直接执行任务，检测到代码写操作后自动触发收尾结构审视。
- **Plan**：先只读探索并生成方案，经用户确认后再动手修改，完成后同样自动审视收尾。
- **Study**：先规划渐进式学习路线与知识图谱，再逐单元交互式讲解、验收与复盘。
- **Interview**：结合本地知识库按题目数量与题型开展模拟面试，支持打开编辑器现场编码与逐题评分报告。

![Agent 工作区](./icon/md-6.png)

### 3. OpenPencil 画布（`remote-Design`）
基于 Skia 的矢量 UI 设计工具，支持多页面、Auto Layout、组件复用、内置离线图标库以及 `.fig / .svg / .png` 导入导出。Plan 模式采用类 Stitch 的分阶段绘制流：**先建立色卡、排版与基础组件库 → 再复用组件绘制主页面与其余页面 → 最后做布局审计**。

![OpenPencil 画布](./icon/md-3.png)

### 4. 知识库（`remote-Rag`）
本地文档向量化与检索中心：支持拖拽导入 Markdown/文本或关联本地文件夹，后台队列自动切片并调用 **Ollama** 生成向量、写入向量数据库（默认 **PostgreSQL + pgvector**，支持适配器扩展）；提供分段预览、检索开关、多选批量操作，并在底部 Dock 实时展示数据库与 Ollama 连接状态。

![知识库](./icon/md-4.png)

### 5. 工具中心（`remote-Tools`）
统一管理扩展插件与动态微应用：支持通过 URL（OTA）或直接拖入 `.zip` / `.dist` 完成安装与更新，提供启停、查看文档、版本回滚与卸载能力。

![工具中心](./icon/md-5.png)

---

## 部署与运行

### 环境要求
- **Node.js** `>= 20`（推荐 22+）与 **pnpm** `10.x`
- **.NET SDK** `10.0`（用于编译各微应用的 C# Native 模块）
- **可选（使用知识库 RAG 时）**：本地或远程 **Ollama**（拉取嵌入模型如 `bge-m3`）与 **PostgreSQL（启用 `pgvector` 扩展）**

### 1. 本地开发启动
```bash
# 1. 安装依赖
pnpm install

# 2. 编译所有微应用的 .NET Native 模块
pnpm build:native
pnpm --filter remote-rag build:native

# 3. 启动 Electron 桌面端 + Host + 工具中心
pnpm dev:desktop
```

按需在独立终端启动对应微应用开发服务，或直接打包后拖入「工具中心」安装：
```bash
pnpm dev:chat     # :3001
pnpm dev:agent    # :3002
pnpm dev:design   # :3004
pnpm --filter remote-rag dev
```

### 2. 打包微应用与插件（`.zip`）
将微应用打包为可动态安装的 `.zip`（输出到各微应用下的 `.dist/` 目录）：
```bash
# 打包 chat / agent / design
pnpm pack:remotes

# 打包知识库（remote-rag）
pnpm --filter remote-rag pack:remote
```

打包独立插件（位于 `tools/` 下，输出到各自的 `.dist/` 目录）：
```bash
pnpm --filter @kiriyama-agent/openpencil-plugin pack:plugin
pnpm --filter @kiriyama-agent/rag-plugin pack:plugin
pnpm --filter @kiriyama-agent/snapdom-screenshot-plugin pack:plugin
```
打开桌面端的 **工具中心**，将生成的 `.zip` 拖入页面即可完成安装或热更新（若更新了 C# Native DLL，重启桌面端后生效）。

### 3. 构建桌面端安装包
```bash
# 构建前端托管产物
pnpm build:desktop

# 按目标平台打包 Electron 安装包（输出到 apps/desktop/dist/）
pnpm --filter desktop build:win     # Windows
pnpm --filter desktop build:mac     # macOS
pnpm --filter desktop build:linux   # Linux
```

### 4. 测试与代码检查
```bash
pnpm lint                       # Oxlint 静态检查
pnpm typecheck:fe               # TypeScript / vue-tsc 类型检查
dotnet test Platform.slnx       # 运行 .NET 单元测试
```

---

## 项目结构

```text
AgentWebApplication/
├── apps/
│   ├── host-app/         # 微前端外壳（导航、KeepAlive、底部 Dock、设置中心）
│   ├── desktop/          # Electron 主进程（IPC、N-API 宿主、插件线程、OTA）
│   ├── remote-Chat/      # 聊天微应用 + native/Maf.Chat
│   ├── remote-Agent/     # Agent 工作区 + native/Maf.Agent
│   ├── remote-Design/    # OpenPencil 画布 + native/Maf.Design
│   ├── remote-Rag/       # 知识库微应用 + native/Maf.Rag
│   ├── remote-Tools/     # 微应用与插件管理中心
│   └── packages/         # 内部共享包（design-system / remote-sdk / plugin-tool / fs 等）
├── tools/                # 独立插件（openpencil-plugin / rag-plugin / snapdom-screenshot-plugin）
├── icon/                 # 应用图标与文档截图
├── Platform.slnx         # .NET 10 解决方案
└── AGENTS.md             # 架构约束与协作规范
```
