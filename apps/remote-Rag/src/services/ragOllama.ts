import { computed, ref } from 'vue'
import { unwrapMaf, type MafBridge } from '@kiriyama-agent/remote-sdk'

export type OllamaConnectionState =
  | 'unconfigured'
  | 'disconnected'
  | 'connecting'
  | 'connected'
  | 'error'

export interface OllamaConfig {
  enabled: boolean
  baseUrl: string
  heartbeatIntervalSeconds: number
  embeddingModel: string
  embeddingDimensions: number | null
}

export interface OllamaConnectionStatus {
  state: OllamaConnectionState
  baseUrl: string
  version?: string | null
  embeddingModel?: string | null
  embeddingDimensions?: number | null
  latencyMs?: number | null
  error?: string | null
  checkedAt: number
}

export interface OllamaModelDto {
  name: string
  size: number
  family?: string | null
  parameterSize?: string | null
  quantizationLevel?: string | null
  modifiedAt?: string | null
  isEmbedding: boolean
  embeddingDimensions?: number | null
}

export interface OllamaModelDetailDto {
  model: string
  capabilities: string[]
  embeddingDimensions?: number | null
  contextLength?: number | null
  family?: string | null
  parameterSize?: string | null
}

export interface OllamaPullStateDto {
  running: boolean
  model?: string | null
  status: string
  completed: number
  total: number
  percent: number
  error?: string | null
  updatedAt: number
}

export type ChunkTokenizer = 'cl100k_base' | 'o200k_base' | 'char' | 'heuristic'

export interface ChunkingConfig {
  chunkSize: number
  chunkOverlap: number
  separators: string[]
  tokenizer: ChunkTokenizer
}

export interface RecommendedEmbeddingModel {
  name: string
  label: string
  dimensions: string
  sizeHint: string
  description: string
}

export const RECOMMENDED_EMBEDDING_MODELS: readonly RecommendedEmbeddingModel[] = [
  {
    name: 'bge-m3',
    label: 'BGE-M3',
    dimensions: '1024d',
    sizeHint: '~1.2 GB',
    description: '多语言（中英表现优异），支持长上下文',
  },
  {
    name: 'nomic-embed-text',
    label: 'Nomic Embed',
    dimensions: '768d',
    sizeHint: '~274 MB',
    description: '轻量高速，适合常规英文与代码文档',
  },
  {
    name: 'mxbai-embed-large',
    label: 'MxBai Large',
    dimensions: '1024d',
    sizeHint: '~670 MB',
    description: '高精度检索模型，适合英文技术资料',
  },
  {
    name: 'qwen3-embedding',
    label: 'Qwen3 Embedding',
    dimensions: '可变维度',
    sizeHint: '~4.7 GB',
    description: '通义新一代嵌入模型，中英代码综合能力强',
  },
] as const

export interface TokenizerOption {
  id: ChunkTokenizer
  label: string
  description: string
}

export const TOKENIZER_OPTIONS: readonly TokenizerOption[] = [
  {
    id: 'cl100k_base',
    label: 'cl100k_base',
    description: '通用词表估算，兼顾中英文与代码',
  },
  {
    id: 'o200k_base',
    label: 'o200k_base',
    description: '大词表估算，中文压缩率更高',
  },
  {
    id: 'heuristic',
    label: '启发式估算',
    description: '按中英文字符与空白快速估算，开销最低',
  },
  {
    id: 'char',
    label: '按字符数切分',
    description: '直接以字符长度作为切分单位',
  },
] as const

export const DEFAULT_SEPARATORS: readonly string[] = [
  '\n\n',
  '\n',
  '。',
  '！',
  '？',
  '. ',
  ' ',
  '',
]

export const DEFAULT_OLLAMA_CONFIG: OllamaConfig = {
  enabled: true,
  baseUrl: 'http://127.0.0.1:11434',
  heartbeatIntervalSeconds: 15,
  embeddingModel: '',
  embeddingDimensions: null,
}

export const DEFAULT_CHUNKING_CONFIG: ChunkingConfig = {
  chunkSize: 512,
  chunkOverlap: 64,
  separators: [...DEFAULT_SEPARATORS],
  tokenizer: 'cl100k_base',
}

export const OLLAMA_ICON_URL = 'https://cdn.simpleicons.org/ollama/69499A'

const ollamaConfig = ref<OllamaConfig>({ ...DEFAULT_OLLAMA_CONFIG })
const ollamaStatus = ref<OllamaConnectionStatus>({
  state: 'unconfigured',
  baseUrl: DEFAULT_OLLAMA_CONFIG.baseUrl,
  checkedAt: Date.now(),
})
const chunkingConfig = ref<ChunkingConfig>({
  ...DEFAULT_CHUNKING_CONFIG,
  separators: [...DEFAULT_SEPARATORS],
})
const models = ref<OllamaModelDto[]>([])
const pullState = ref<OllamaPullStateDto>({
  running: false,
  model: null,
  status: 'idle',
  completed: 0,
  total: 0,
  percent: 0,
  error: null,
  updatedAt: Date.now(),
})

const savingOllama = ref(false)
const testingOllama = ref(false)
const loadingModels = ref(false)
const savingChunking = ref(false)

let boundBridge: MafBridge | null = null
let statusPollTimer: ReturnType<typeof setInterval> | null = null
let statusSubscribers = 0
let pullPollTimer: ReturnType<typeof setInterval> | null = null

export function bindRagOllamaBridge(bridge: MafBridge | null | undefined): void {
  if (bridge && bridge.isAvailable) {
    boundBridge = bridge
  }
}

async function refreshStatus(): Promise<OllamaConnectionStatus | null> {
  if (!boundBridge?.isAvailable) return null
  try {
    const next = unwrapMaf(
      await boundBridge.invoke<OllamaConnectionStatus>('Ollama.getStatus', {})
    )
    ollamaStatus.value = next
    return next
  } catch {
    return null
  }
}

async function refreshPullState(): Promise<OllamaPullStateDto | null> {
  if (!boundBridge?.isAvailable) return null
  try {
    const next = unwrapMaf(await boundBridge.invoke<OllamaPullStateDto>('Ollama.pullStatus', {}))
    const wasRunning = pullState.value.running
    pullState.value = next
    if (!next.running) {
      stopPullPolling()
      if (wasRunning && next.status === 'success') {
        void listModels()
      }
    }
    return next
  } catch {
    return null
  }
}

function startPullPolling(): void {
  if (pullPollTimer) return
  pullPollTimer = setInterval(() => {
    void refreshPullState()
  }, 800)
}

function stopPullPolling(): void {
  if (!pullPollTimer) return
  clearInterval(pullPollTimer)
  pullPollTimer = null
}

async function loadAll(): Promise<void> {
  if (!boundBridge?.isAvailable) return
  try {
    const [cfg, st, chunk, pull] = await Promise.all([
      boundBridge.invoke<OllamaConfig>('Ollama.getConfig', {}),
      boundBridge.invoke<OllamaConnectionStatus>('Ollama.getStatus', {}),
      boundBridge.invoke<ChunkingConfig>('Ollama.getChunkingConfig', {}),
      boundBridge.invoke<OllamaPullStateDto>('Ollama.pullStatus', {}),
    ])
    ollamaConfig.value = unwrapMaf(cfg)
    ollamaStatus.value = unwrapMaf(st)
    chunkingConfig.value = unwrapMaf(chunk)
    const pullVal = unwrapMaf(pull)
    pullState.value = pullVal
    if (pullVal.running) {
      startPullPolling()
    }
  } catch {
    // 保持默认状态，避免阻塞界面
  }
}

async function saveOllamaConfig(next: OllamaConfig): Promise<OllamaConfig | null> {
  if (!boundBridge?.isAvailable || savingOllama.value) return null
  savingOllama.value = true
  try {
    const saved = unwrapMaf(await boundBridge.invoke<OllamaConfig>('Ollama.saveConfig', next))
    ollamaConfig.value = saved
    setTimeout(() => void refreshStatus(), 250)
    setTimeout(() => void refreshStatus(), 1000)
    return saved
  } finally {
    savingOllama.value = false
  }
}

async function testOllama(override: OllamaConfig): Promise<OllamaConnectionStatus> {
  if (!boundBridge?.isAvailable) {
    return {
      state: 'error',
      baseUrl: override.baseUrl,
      error: '仅在桌面端宿主环境下支持 Ollama 连接探测',
      checkedAt: Date.now(),
    }
  }
  testingOllama.value = true
  try {
    return unwrapMaf(await boundBridge.invoke<OllamaConnectionStatus>('Ollama.test', override))
  } catch (err) {
    return {
      state: 'error',
      baseUrl: override.baseUrl,
      error: err instanceof Error ? err.message : String(err),
      checkedAt: Date.now(),
    }
  } finally {
    testingOllama.value = false
  }
}

async function listModels(baseUrl?: string): Promise<OllamaModelDto[]> {
  if (!boundBridge?.isAvailable) return []
  loadingModels.value = true
  try {
    const list = unwrapMaf(
      await boundBridge.invoke<OllamaModelDto[]>('Ollama.listModels', { baseUrl })
    )
    models.value = list
    return list
  } catch {
    return []
  } finally {
    loadingModels.value = false
  }
}

async function showModel(model: string, baseUrl?: string): Promise<OllamaModelDetailDto | null> {
  if (!boundBridge?.isAvailable || !model.trim()) return null
  try {
    return unwrapMaf(
      await boundBridge.invoke<OllamaModelDetailDto>('Ollama.showModel', { baseUrl, model })
    )
  } catch {
    return null
  }
}

async function startPull(model: string, baseUrl?: string): Promise<OllamaPullStateDto | null> {
  if (!boundBridge?.isAvailable || !model.trim()) return null
  const next = unwrapMaf(
    await boundBridge.invoke<OllamaPullStateDto>('Ollama.pullStart', {
      baseUrl,
      model: model.trim(),
    })
  )
  pullState.value = next
  if (next.running) {
    startPullPolling()
  }
  return next
}

async function cancelPull(): Promise<OllamaPullStateDto | null> {
  if (!boundBridge?.isAvailable) return null
  const next = unwrapMaf(await boundBridge.invoke<OllamaPullStateDto>('Ollama.pullCancel', {}))
  pullState.value = next
  stopPullPolling()
  return next
}

async function saveChunkingConfig(next: ChunkingConfig): Promise<ChunkingConfig | null> {
  if (!boundBridge?.isAvailable || savingChunking.value) return null
  savingChunking.value = true
  try {
    const saved = unwrapMaf(
      await boundBridge.invoke<ChunkingConfig>('Ollama.saveChunkingConfig', next)
    )
    chunkingConfig.value = saved
    return saved
  } finally {
    savingChunking.value = false
  }
}

function subscribeStatusPolling(): () => void {
  statusSubscribers += 1
  if (!statusPollTimer) {
    statusPollTimer = setInterval(() => {
      void refreshStatus()
    }, 5_000)
  }
  return () => {
    statusSubscribers = Math.max(0, statusSubscribers - 1)
    if (statusSubscribers === 0 && statusPollTimer) {
      clearInterval(statusPollTimer)
      statusPollTimer = null
    }
  }
}

export function formatBytes(bytes: number): string {
  if (!bytes || bytes <= 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB']
  let value = bytes
  let idx = 0
  while (value >= 1024 && idx < units.length - 1) {
    value /= 1024
    idx += 1
  }
  return `${value.toFixed(idx >= 2 ? 1 : 0)} ${units[idx]}`
}

export function escapeSeparator(sep: string): string {
  if (sep === '') return '""'
  if (sep === ' ') return '␣'
  return sep.replace(/\\/g, '\\\\').replace(/\n/g, '\\n').replace(/\r/g, '\\r').replace(/\t/g, '\\t')
}

export function unescapeSeparator(input: string): string {
  if (input === '""') return ''
  if (input === '␣') return ' '
  return input
    .replace(/\\n/g, '\n')
    .replace(/\\r/g, '\r')
    .replace(/\\t/g, '\t')
    .replace(/\\\\/g, '\\')
}

export function useRagOllama(bridge?: MafBridge | null) {
  bindRagOllamaBridge(bridge)

  return {
    ollamaConfig: computed(() => ollamaConfig.value),
    ollamaStatus: computed(() => ollamaStatus.value),
    chunkingConfig: computed(() => chunkingConfig.value),
    models: computed(() => models.value),
    pullState: computed(() => pullState.value),
    savingOllama: computed(() => savingOllama.value),
    testingOllama: computed(() => testingOllama.value),
    loadingModels: computed(() => loadingModels.value),
    savingChunking: computed(() => savingChunking.value),
    available: computed(() => Boolean(boundBridge?.isAvailable)),
    loadAll,
    refreshStatus,
    saveOllamaConfig,
    testOllama,
    listModels,
    showModel,
    startPull,
    cancelPull,
    saveChunkingConfig,
    subscribeStatusPolling,
  }
}
