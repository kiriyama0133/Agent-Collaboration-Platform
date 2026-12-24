import { computed, ref } from 'vue'
import { unwrapMaf, type MafBridge } from '@kiriyama-agent/remote-sdk'

export type DocumentStatus = 'pending' | 'indexing' | 'ready' | 'error'
export type DocumentFilterStatus = 'all' | 'ready' | 'indexing' | 'error'

export interface RagSourceDto {
  id: string
  path: string
  name: string
  watchEnabled: boolean
  documentCount: number
  lastScannedAt?: number | null
  createdAt: number
}

export interface RagDocumentDto {
  id: string
  sourceId?: string | null
  name: string
  sourceLabel: string
  filePath?: string | null
  format: string
  sizeBytes: number
  contentHash: string
  status: DocumentStatus
  errorMessage?: string | null
  chunkCount: number
  enabled: boolean
  pinned: boolean
  strategy?: string | null
  embeddingModel?: string | null
  updatedAt: number
}

export interface PagedDocumentsDto {
  items: RagDocumentDto[]
  total: number
  page: number
  pageSize: number
}

export interface RagChunkDto {
  id: string
  documentId: string
  chunkIndex: number
  headingPath?: string | null
  content: string
  tokenCount: number
  enabled: boolean
}

export interface RagStatsDto {
  totalDocuments: number
  readyDocuments: number
  totalChunks: number
  sourceCount: number
  totalBytes: number
}

export interface IndexQueueStatusDto {
  running: boolean
  pendingCount: number
  currentDocumentId?: string | null
  currentDocumentName?: string | null
  processedChunks: number
  totalChunks: number
  percent: number
  stage: string
  lastError?: string | null
  updatedAt: number
}

export interface ImportSummaryDto {
  added: number
  updated: number
  skipped: number
  failed: number
  queuedDocumentIds: string[]
}

const documents = ref<RagDocumentDto[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(20)
const filterStatus = ref<DocumentFilterStatus>('all')
const filterQuery = ref('')

const sources = ref<RagSourceDto[]>([])
const stats = ref<RagStatsDto>({
  totalDocuments: 0,
  readyDocuments: 0,
  totalChunks: 0,
  sourceCount: 0,
  totalBytes: 0,
})
const queueStatus = ref<IndexQueueStatusDto>({
  running: false,
  pendingCount: 0,
  currentDocumentId: null,
  currentDocumentName: null,
  processedChunks: 0,
  totalChunks: 0,
  percent: 0,
  stage: '空闲',
  lastError: null,
  updatedAt: Date.now(),
})

const loading = ref(false)

let boundBridge: MafBridge | null = null
let pollTimer: ReturnType<typeof setTimeout> | null = null
let pollSubscribers = 0

export function bindRagDocumentBridge(bridge: MafBridge | null | undefined): void {
  if (bridge && bridge.isAvailable) {
    boundBridge = bridge
  }
}

async function refreshAll(): Promise<void> {
  if (!boundBridge?.isAvailable) return
  try {
    const [docsRes, sourcesRes, statsRes, queueRes] = await Promise.all([
      boundBridge.invoke<PagedDocumentsDto>('Document.list', {
        status: filterStatus.value,
        query: filterQuery.value,
        page: page.value,
        pageSize: pageSize.value,
      }),
      boundBridge.invoke<RagSourceDto[]>('Document.listSources', {}),
      boundBridge.invoke<RagStatsDto>('Document.getStats', {}),
      boundBridge.invoke<IndexQueueStatusDto>('Document.getQueueStatus', {}),
    ])
    const paged = unwrapMaf(docsRes)
    documents.value = paged.items
    total.value = paged.total
    page.value = paged.page
    pageSize.value = paged.pageSize
    sources.value = unwrapMaf(sourcesRes)
    stats.value = unwrapMaf(statsRes)
    queueStatus.value = unwrapMaf(queueRes)
  } catch {
    // 保持当前视图状态
  }
}

async function loadInitial(): Promise<void> {
  if (!boundBridge?.isAvailable) return
  loading.value = true
  try {
    await refreshAll()
  } finally {
    loading.value = false
  }
}

async function setFilter(status: DocumentFilterStatus, query: string): Promise<void> {
  filterStatus.value = status
  filterQuery.value = query
  page.value = 1
  await refreshAll()
}

async function setPage(nextPage: number): Promise<void> {
  page.value = Math.max(1, nextPage)
  await refreshAll()
}

async function setPageSize(nextSize: number): Promise<void> {
  pageSize.value = Math.max(1, nextSize)
  page.value = 1
  await refreshAll()
}

async function pollTick(): Promise<void> {
  if (!boundBridge?.isAvailable || pollSubscribers <= 0) return
  const wasRunning = queueStatus.value.running || queueStatus.value.pendingCount > 0
  try {
    const nextQueue = unwrapMaf(
      await boundBridge.invoke<IndexQueueStatusDto>('Document.getQueueStatus', {})
    )
    queueStatus.value = nextQueue
    const isNowRunning = nextQueue.running || nextQueue.pendingCount > 0
    if (isNowRunning || wasRunning) {
      await refreshAll()
    }
  } catch {
    // 忽略单次轮询失败
  }

  if (pollSubscribers > 0) {
    const delay = queueStatus.value.running || queueStatus.value.pendingCount > 0 ? 1_000 : 5_000
    pollTimer = setTimeout(() => {
      void pollTick()
    }, delay)
  }
}

function subscribePolling(): () => void {
  pollSubscribers += 1
  if (!pollTimer) {
    pollTimer = setTimeout(() => {
      void pollTick()
    }, 1_200)
  }
  return () => {
    pollSubscribers = Math.max(0, pollSubscribers - 1)
    if (pollSubscribers === 0 && pollTimer) {
      clearTimeout(pollTimer)
      pollTimer = null
    }
  }
}

function triggerFastRefresh(): void {
  void refreshAll()
  if (pollTimer) {
    clearTimeout(pollTimer)
    pollTimer = setTimeout(() => {
      void pollTick()
    }, 600)
  }
}

async function importFiles(paths: string[], strategy?: string): Promise<ImportSummaryDto> {
  if (!boundBridge?.isAvailable) {
    throw new Error('文档导入仅在桌面端可用')
  }
  const summary = unwrapMaf(
    await boundBridge.invoke<ImportSummaryDto>('Document.importFiles', { paths, strategy })
  )
  triggerFastRefresh()
  return summary
}

async function importFolder(
  path: string,
  watchEnabled: boolean,
  strategy?: string
): Promise<ImportSummaryDto> {
  if (!boundBridge?.isAvailable) {
    throw new Error('关联文件夹仅在桌面端可用')
  }
  const summary = unwrapMaf(
    await boundBridge.invoke<ImportSummaryDto>('Document.importFolder', {
      path,
      watchEnabled,
      strategy,
    })
  )
  triggerFastRefresh()
  return summary
}

async function importText(
  title: string,
  content: string,
  sourceLabel?: string,
  strategy?: string
): Promise<RagDocumentDto> {
  if (!boundBridge?.isAvailable) {
    throw new Error('文本导入仅在桌面端可用')
  }
  const doc = unwrapMaf(
    await boundBridge.invoke<RagDocumentDto>('Document.importText', {
      title,
      content,
      sourceLabel,
      strategy,
    })
  )
  triggerFastRefresh()
  return doc
}

async function reindexDocuments(ids: string[]): Promise<void> {
  if (!boundBridge?.isAvailable || ids.length === 0) return
  unwrapMaf(await boundBridge.invoke('Document.reindex', { ids }))
  triggerFastRefresh()
}

async function setDocumentEnabled(id: string, enabled: boolean): Promise<void> {
  if (!boundBridge?.isAvailable) return
  unwrapMaf(await boundBridge.invoke('Document.setEnabled', { id, enabled }))
  const target = documents.value.find((d) => d.id === id)
  if (target) target.enabled = enabled
}

async function setDocumentsEnabled(ids: string[], enabled: boolean): Promise<void> {
  if (!boundBridge?.isAvailable || ids.length === 0) return
  unwrapMaf(await boundBridge.invoke('Document.setEnabledBatch', { ids, enabled }))
  const idSet = new Set(ids)
  for (const doc of documents.value) {
    if (idSet.has(doc.id)) doc.enabled = enabled
  }
}

async function setDocumentPinned(id: string, pinned: boolean): Promise<void> {
  if (!boundBridge?.isAvailable) return
  unwrapMaf(await boundBridge.invoke('Document.setPinned', { id, pinned }))
  await refreshAll()
}

async function deleteDocuments(ids: string[]): Promise<void> {
  if (!boundBridge?.isAvailable || ids.length === 0) return
  unwrapMaf(await boundBridge.invoke('Document.delete', { ids }))
  await refreshAll()
}

async function listChunks(documentId: string): Promise<RagChunkDto[]> {
  if (!boundBridge?.isAvailable) return []
  return unwrapMaf(
    await boundBridge.invoke<RagChunkDto[]>('Document.listChunks', { id: documentId })
  )
}

async function setChunkEnabled(chunkId: string, enabled: boolean): Promise<void> {
  if (!boundBridge?.isAvailable) return
  unwrapMaf(await boundBridge.invoke('Document.setChunkEnabled', { chunkId, enabled }))
}

function pad2(n: number): string {
  return String(n).padStart(2, '0')
}

export function formatDocTime(ts: number): string {
  if (!ts) return '—'
  const d = new Date(ts)
  return `${pad2(d.getMonth() + 1)}-${pad2(d.getDate())} ${pad2(d.getHours())}:${pad2(d.getMinutes())}`
}

export function useRagDocuments(bridge?: MafBridge | null) {
  bindRagDocumentBridge(bridge)

  return {
    documents: computed(() => documents.value),
    total: computed(() => total.value),
    page: computed(() => page.value),
    pageSize: computed(() => pageSize.value),
    sources: computed(() => sources.value),
    stats: computed(() => stats.value),
    queueStatus: computed(() => queueStatus.value),
    loading: computed(() => loading.value),
    available: computed(() => Boolean(boundBridge?.isAvailable)),
    loadInitial,
    refreshAll,
    setFilter,
    setPage,
    setPageSize,
    subscribePolling,
    importFiles,
    importFolder,
    importText,
    reindexDocuments,
    setDocumentEnabled,
    setDocumentsEnabled,
    setDocumentPinned,
    deleteDocuments,
    listChunks,
    setChunkEnabled,
  }
}
