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

### 3.3 Frontend Architecture / 前端架构
- **Micro-frontend / 微前端**: Uses `@module-federation/vite` exclusively — no `qiankun`. Main app (`host-app`) handles routing and global state; remote apps are loaded as federated modules, never as runtime-injected sub-apps.
  - **[CN]** 微前端**统一使用 `@module-federation/vite`，不使用 `qiankun`**。宿主应用（`host-app`）负责路由与全局状态；子应用以联邦模块形式加载。
- **State Management / 状态管理**:
  - **[EN]** `vue` and `pinia` MUST be configured with `singleton: true` in Module Federation (`shared`). This guarantees all host and remote applications share a single Vue and Pinia runtime instance while keeping each application's internal Store definitions naturally isolated. For global states (logged-in user info, theme, locale/language, etc.), a single authoritative source of truth MUST be established by the Host application (`host-app`). The global state lives in the shared package `@agent/app-state`, which exports the single Pinia instance and the `globalStore` instance; the Host initializes it at startup. `@agent/app-state` MUST be declared as a singleton in federation `shared` so every micro-app gets the same instance. Remote applications import `globalStore` from `@agent/app-state` and must never import federated module ids such as `host_app/*` as source imports.
  - **[CN]** 必须在 Module Federation 配置中将 `vue` 和 `pinia` 设置为 `singleton: true`。这确保所有应用共享同一个 Vue 和 Pinia 运行时实例，为跨应用状态共享奠定基础；同时各个应用内部的 Store 定义本身是天然隔离的，互不干扰。对于登录用户信息、主题、语言等全局状态，必须建立一个单一的、权威的数据源，由宿主应用（`host-app`）担任该角色。全局状态统一定义在共享包 `@agent/app-state`（导出唯一的 Pinia 实例与 `globalStore`），由宿主在启动时初始化；该包必须在 `shared` 中声明为 `singleton: true`，保证各微应用拿到同一实例。远程应用从 `@agent/app-state` 导入 `globalStore`，严禁把 `host_app/*` 这类联邦模块名当源码路径导入。
- **Environment Variables / 环境变量**: Single source of truth is `apps/host-app/.env.development` and `apps/host-app/.env.production`. Every frontend app points its Vite `envDir` at `apps/host-app`, so remotes and shared packages read the same values. Backend entry (`VITE_API_BASE_URL`), micro-app origins and timeouts live only there — no hardcoded URLs or `localhost` ports in code or `vite.config.ts`.
  - **[CN]** 环境变量唯一来源是 `apps/host-app/.env.development` 与 `apps/host-app/.env.production`。所有前端应用的 Vite `envDir` 均指向 `apps/host-app`，子应用与公共包读到同一份值。后端入口（`VITE_API_BASE_URL`）、微应用地址、超时时间只在这里定义，代码与 `vite.config.ts` 中不允许硬编码地址或端口。
- **Apps**: `host-app` (Host), `remote-Chat`, Studio, Workflow, Knowledge.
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

## 6. Code Generation Template / 代码生成模板要求
When generating C# backend code, always include:
1. The Entity/Aggregate Root.
2. The corresponding Command/Query and Handler.
3. The FluentValidation validator.
4. xUnit tests mocking `IScopedMediator` or DB contexts.
When generating frontend code, always:
1. Use functional components and hooks.
2. Put shared types in `packages/contracts`.