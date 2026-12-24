# RAG 知识库检索插件

通过 `@kiriyama-agent/plugin-tool` 向全平台微应用（`appIds: ['*']`）注入本地知识库检索能力，实现 `remote-Rag` 与 `remote-Agent` / `remote-Chat` 的完全解耦。

## 提供工具
- `rag_search`：基于 Ollama 嵌入与向量数据库（pgvector / Qdrant）执行语义检索，返回带文档名、章节路径与相似度的 Top-K 分段。
- `rag_list_documents`：列出已就绪且参与检索的知识库文档，支持按名称/路径筛选。
- `rag_stats`：查询知识库整体规模（文档数、已索引分段数、总大小）。

## UI 扩展
- `composer:toolbar`：在对话输入框工具栏注入「知识库范围选择器」，可点选指定文档作为本次对话的检索范围。
