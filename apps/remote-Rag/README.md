# 知识库（remote-rag）

面向向量检索与知识库管理的独立微应用：
- 独立 C# Native 模块（`Maf.Rag.dll`）：配置存储在微应用私有 SQLite（`stores/rag.db`）中，与宿主完全解耦。
- 支持 PostgreSQL + `pgvector` 单长连接、可配置心跳检测间隔（`SELECT 1`）与指数退避断线重连。
- 通过 `settingsTab` 向宿主注册「知识库与数据库」设置页签，通过 `dockWidgets`（`bottom-left`）向底部状态栏注册数据库连接仪表。
