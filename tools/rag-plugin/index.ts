import {
  definePlugin,
  defineTool,
  z,
  type ToolContext,
} from '@kiriyama-agent/plugin-tool'
import { RAG_SEARCH_CAPABILITY_ID, ragDocPickerExtension } from './ui/index'

export { RAG_SEARCH_CAPABILITY_ID }

interface RagPluginConfig {
  defaultTopK?: number
  minScore?: number
}

interface RagSearchHit {
  chunkId: string
  documentId: string
  documentName: string
  sourceLabel: string
  headingPath?: string | null
  content: string
  score: number
  chunkIndex: number
}

interface RagSearchResponse {
  query: string
  embeddingModel: string
  dimensions: number
  elapsedMs: number
  hits: RagSearchHit[]
}

interface RagDocumentSummary {
  id: string
  name: string
  sourceLabel: string
  format: string
  chunkCount: number
  updatedAt: number
}

interface RagSearchCapability {
  isReady(): boolean
  search(options: {
    query: string
    topK?: number
    minScore?: number
    documentIds?: string[]
  }): Promise<RagSearchResponse>
  listDocuments(options?: {
    query?: string
    page?: number
    pageSize?: number
  }): Promise<{ items: RagDocumentSummary[]; total: number; page: number; pageSize: number }>
  getStats(): Promise<{
    totalDocuments: number
    readyDocuments: number
    totalChunks: number
    sourceCount: number
    totalBytes: number
  }>
}

function resolveRagCapability(context: ToolContext<RagPluginConfig>): RagSearchCapability {
  const cap = context.getCapability<RagSearchCapability>(RAG_SEARCH_CAPABILITY_ID)
  if (!cap || !cap.isReady()) {
    throw new Error('知识库检索能力未就绪，请确认「知识库」微应用已启用且向量数据库与 Ollama 已连接。')
  }
  return cap
}

const ragSearchTool = defineTool({
  name: 'rag_search',
  description:
    'Search the user local RAG knowledge base by semantic similarity. Returns top-K relevant document chunks with documentName, headingPath, score, and content. Always cite the documentName and headingPath when answering based on retrieved chunks.',
  parameters: z.object({
    query: z.string().min(1).describe('Natural language search query or technical keywords.'),
    topK: z
      .number()
      .int()
      .min(1)
      .max(20)
      .optional()
      .describe('Maximum number of chunks to return (default 6).'),
    minScore: z
      .number()
      .min(0)
      .max(1)
      .optional()
      .describe('Minimum cosine similarity threshold between 0 and 1 (default 0.2).'),
    documentIds: z
      .array(z.string().min(1))
      .optional()
      .describe('Optional list of document IDs to restrict the search scope.'),
  }),
  async execute(args, context: ToolContext<RagPluginConfig>) {
    const cap = resolveRagCapability(context)
    const defaultTopK = typeof context.config.defaultTopK === 'number' ? context.config.defaultTopK : 6
    const defaultMinScore = typeof context.config.minScore === 'number' ? context.config.minScore : 0.2

    const result = await cap.search({
      query: args.query,
      topK: args.topK ?? defaultTopK,
      minScore: args.minScore ?? defaultMinScore,
      documentIds: args.documentIds,
    })

    if (result.hits.length === 0) {
      return `未在知识库中检索到与「${result.query}」相关的高匹配分段（耗时 ${result.elapsedMs}ms）。`
    }

    const formatted = result.hits
      .map((h, i) => {
        const loc = h.headingPath ? `${h.documentName} > ${h.headingPath}` : h.documentName
        return `[#${i + 1}] ${loc} (score=${h.score})\n${h.content}`
      })
      .join('\n\n---\n\n')

    return `检索到 ${result.hits.length} 条知识库分段（模型：${result.embeddingModel}，耗时 ${result.elapsedMs}ms）：\n\n${formatted}`
  },
})

const ragListDocumentsTool = defineTool({
  name: 'rag_list_documents',
  description:
    'List ready and enabled documents in the local RAG knowledge base. Use this to discover available notes/articles or find documentIds before calling rag_search.',
  parameters: z.object({
    query: z.string().optional().describe('Optional substring filter on document name or path.'),
    page: z.number().int().min(1).optional().describe('Page number (default 1).'),
    pageSize: z.number().int().min(1).max(50).optional().describe('Page size (default 20).'),
  }),
  async execute(args, context: ToolContext<RagPluginConfig>) {
    const cap = resolveRagCapability(context)
    const res = await cap.listDocuments({
      query: args.query,
      page: args.page ?? 1,
      pageSize: args.pageSize ?? 20,
    })

    if (res.items.length === 0) {
      return '知识库中暂无符合条件的已就绪文档。'
    }

    const lines = res.items.map(
      (d) => `- ${d.name} (id=${d.id}, 来源=${d.sourceLabel}, 分段=${d.chunkCount})`
    )
    return `共 ${res.total} 份已就绪文档（当前第 ${res.page} 页，展示 ${res.items.length} 份）：\n${lines.join('\n')}`
  },
})

const ragStatsTool = defineTool({
  name: 'rag_stats',
  description: 'Get summary statistics of the local RAG knowledge base (document count, ready count, total indexed chunks).',
  parameters: z.object({}),
  async execute(_args, context: ToolContext<RagPluginConfig>) {
    const cap = resolveRagCapability(context)
    const stats = await cap.getStats()
    return `知识库概览：共 ${stats.totalDocuments} 份文档（已就绪 ${stats.readyDocuments} 份），已索引 ${stats.totalChunks} 个分段，关联 ${stats.sourceCount} 个本地目录。`
  },
})

export const ragPlugin = definePlugin<RagPluginConfig>({
  manifest: {
    id: 'com.kiriyama.rag-knowledge',
    name: 'RAG 知识库检索',
    version: '1.0.1',
    description: '向所有对话与 Agent 微应用注入本地知识库语义检索工具（rag_search / rag_list_documents / rag_stats）与输入框文档引用扩展。',
    icon: 'icon.svg',
    author: 'Kiriyama Agent',
    runtime: 'browser',
    platforms: ['desktop', 'browser'],
    appIds: ['*'],
    config: [
      {
        key: 'defaultTopK',
        label: '默认召回分段数',
        type: 'number',
        required: false,
        defaultValue: 6,
      },
      {
        key: 'minScore',
        label: '最低相似度阈值',
        type: 'number',
        required: false,
        defaultValue: 0.2,
      },
    ],
  },
  tools: [ragSearchTool, ragListDocumentsTool, ragStatsTool],
  uiExtensions: [ragDocPickerExtension],
})

export default ragPlugin
