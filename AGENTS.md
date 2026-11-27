# AI Agent Development Guidelines / AI Agent 开发指南

## 1. Project Overview / 项目概览
**[EN]** This is an AI-driven Agent collaboration and workflow orchestration platform. It features Chat, Agent Studio, Workflow, and Knowledge base modules. The system adopts a microservices architecture (backend) and micro-frontend architecture (frontend), strictly following Domain-Driven Design (DDD) and Clean Architecture principles.
**[CN]** 这是一个基于 AI 的 Agent 协作与工作流编排平台，包含 Chat 聊天、Agent Studio、Workflow 编排、Knowledge 知识库等核心模块。系统采用微服务架构（后端）与微前端架构（前端），严格遵循领域驱动设计（DDD）和整洁架构（Clean Architecture）原则。

## 2. Tech Stack / 核心技术栈
- **Infrastructure / 基础设施**: Docker / Podman (Orchestration via aspire docker nuget tools), Nginx (Reverse Proxy & Static Hosting / 反向代理与静态资源托管), PostgreSQL (Multiple instances / 多实例), MinIO / Aliyun OSS / S3 / Cloudflare R2 (Object Storage / 对象存储).
- **Backend / 后端**: C# / .NET (based on `Gencos.CleanArchitecture.Template`), YARP (API Gateway), Keycloak (OIDC / SSO), RabbitMQ (Message Broker).
- **Frontend / 前端**: TypeScript, Monorepo. Micro-frontend using `federation-vite` and `qiankun`.
- **Authentication / 认证**: 
  - **[EN]** Frontend uses `Identity/SSO` for auth and routing. Main app uses `qiankun` to register micro-apps. Backend `Identity Layer` acts as a proxy for login. Cookie passes Identity to `liff server`, Token is stored in `liff server`.
  - **[CN]** 前端使用 `Identity/SSO` 进行鉴权和路由。主应用使用 `qiankun` 注册微应用。后端 `Identity Layer` 代理登录。Cookie 传递 Identity 给 `liff server`，Token 保存在 `liff server`。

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
- **Micro-frontend / 微前端**: Uses `qiankun` for registration and `federation-vite` for module federation. Main app handles auth/routing.
- **Apps**: Chat, Studio, Workflow, Knowledge.
- **Packages (Shared) / 公共包**:
  - `design-system`: Unified UI specifications.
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
   - **[EN]** Frontend must rely on the main app's `qiankun` context for auth state. Requests must use `api-client`. Backend must validate Keycloak tokens at the Gateway layer.
   - **[CN]** 前端必须依赖主应用的 `qiankun` 上下文获取鉴权状态。请求必须使用 `api-client`。后端必须在网关层校验 Keycloak Token。
6. **Event-Driven Consistency / 事件驱动一致性**:
   - **[EN]** Any cross-service state change must use RabbitMQ with the Outbox pattern. Implement Saga for distributed transactions (e.g., `ConsumeQuota` + `CreateAgent`).
   - **[CN]** 任何跨服务的状态变更必须使用 RabbitMQ 结合 Outbox 模式。分布式事务（如 `扣减配额` + `创建Agent`）必须实现 Saga 模式。

## 6. Code Generation Template / 代码生成模板要求
When generating C# backend code, always include:
1. The Entity/Aggregate Root.
2. The corresponding Command/Query and Handler.
3. The FluentValidation validator.
4. xUnit tests mocking `IScopedMediator` or DB contexts.
When generating frontend code, always:
1. Use functional components and hooks.
2. Put shared types in `packages/contracts`.