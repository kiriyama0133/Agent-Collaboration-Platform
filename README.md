# AgentWebApplication

基于 AI 的 Agent 协作与工作流编排平台。项目采用 Monorepo 架构，包含基于微前端的 Web 客户端与基于 .NET (DDD 整洁架构) 的后端微服务。

## 目录结构

- `apps/`：前端应用（如 Chat, Studio, Workflow 等微前端应用）。
- `packages/`：后端微服务源码（如 `MafService`，内部包含 `WebApi`, `Domain`, `Application` 等分层项目）。
- `docs/`：项目架构与设计文档。
- `scripts/`：自动化脚本集合（如 `dotnet/project-reload.ps1`）。
- `AGENTS.md`：**AI 编码规范与架构上下文指南**（供 Cursor/Copilot 等 AI 工具读取）。
- `Platform.slnx`：后端统一的解决方案文件。

## 快速开始

### 1. 安装依赖
项目使用 `pnpm` 作为包管理器，请在根目录执行：
```bash
pnpm install
```
### 2. 增加服务
如果你想要在这个基础上继续增加后端服务，直接在根目录使用命令:
```bash
pnpm new:service
```

