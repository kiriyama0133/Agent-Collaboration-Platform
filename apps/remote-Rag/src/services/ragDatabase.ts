import { computed, ref } from 'vue'
import { unwrapMaf, type MafBridge } from '@kiriyama-agent/remote-sdk'

export const DATABASE_ENGINES = [
  'pgvector',
  'qdrant',
  'milvus',
  'chroma',
  'weaviate',
  'sqlite_vec',
] as const

export type DatabaseEngine = (typeof DATABASE_ENGINES)[number]

export interface DatabaseEngineMeta {
  id: DatabaseEngine
  label: string
  shortLabel: string
  iconUrl: string
  defaultPort: number
  defaultDatabase: string
  authMode: 'sql' | 'apikey' | 'local'
  supportsPgvector?: boolean
  badge?: string
}

const DEVICON_BASE = 'https://cdn.jsdelivr.net/gh/devicons/devicon@latest/icons'
const SIMPLE_ICONS_BASE = 'https://cdn.simpleicons.org'

export const DATABASE_ENGINE_LIST: readonly DatabaseEngineMeta[] = [
  {
    id: 'pgvector',
    label: 'PostgreSQL',
    shortLabel: 'pgvector',
    iconUrl: `${DEVICON_BASE}/postgresql/postgresql-original.svg`,
    defaultPort: 5432,
    defaultDatabase: 'postgres',
    authMode: 'sql',
    supportsPgvector: true,
    badge: 'pgvector',
  },
  {
    id: 'qdrant',
    label: 'Qdrant',
    shortLabel: 'Qdrant',
    iconUrl: `${SIMPLE_ICONS_BASE}/qdrant/DC244C`,
    defaultPort: 6333,
    defaultDatabase: 'rag_chunks',
    authMode: 'apikey',
    badge: 'REST',
  },
  {
    id: 'milvus',
    label: 'Milvus',
    shortLabel: 'Milvus',
    iconUrl: `${SIMPLE_ICONS_BASE}/milvus/00A1EA`,
    defaultPort: 19530,
    defaultDatabase: 'rag_chunks',
    authMode: 'apikey',
  },
  {
    id: 'chroma',
    label: 'Chroma',
    shortLabel: 'Chroma',
    iconUrl: `${SIMPLE_ICONS_BASE}/chromadb/FF6446`,
    defaultPort: 8000,
    defaultDatabase: 'rag_chunks',
    authMode: 'apikey',
  },
  {
    id: 'weaviate',
    label: 'Weaviate',
    shortLabel: 'Weaviate',
    iconUrl: `${SIMPLE_ICONS_BASE}/weaviate/00D100`,
    defaultPort: 8080,
    defaultDatabase: 'RagChunks',
    authMode: 'apikey',
  },
  {
    id: 'sqlite_vec',
    label: 'SQLite-vec',
    shortLabel: 'SQLite-vec',
    iconUrl: `${DEVICON_BASE}/sqlite/sqlite-original.svg`,
    defaultPort: 0,
    defaultDatabase: '',
    authMode: 'local',
  },
] as const

export function getDatabaseEngineMeta(engine: string): DatabaseEngineMeta {
  const normalized = engine === 'postgresql' ? 'pgvector' : engine === 'sqlite' ? 'sqlite_vec' : engine
  return DATABASE_ENGINE_LIST.find((item) => item.id === normalized) ?? DATABASE_ENGINE_LIST[0]!
}

export interface RagDatabaseConfig {
  enabled: boolean
  engine: DatabaseEngine
  host: string
  port: number
  database: string
  username: string
  password: string
  hasPassword: boolean
  ssl: boolean
  pgvectorEnabled: boolean
  heartbeatIntervalSeconds: number
}

export type RagDatabaseState =
  | 'unconfigured'
  | 'disconnected'
  | 'connecting'
  | 'connected'
  | 'error'

export interface RagDatabaseStatus {
  state: RagDatabaseState
  engine: DatabaseEngine
  host?: string | null
  port?: number
  database?: string | null
  serverVersion?: string | null
  pgvectorVersion?: string | null
  latencyMs?: number | null
  error?: string | null
  checkedAt: number
}

export const DEFAULT_RAG_DB_CONFIG: RagDatabaseConfig = {
  enabled: false,
  engine: 'pgvector',
  host: '127.0.0.1',
  port: 5432,
  database: 'postgres',
  username: 'postgres',
  password: '',
  hasPassword: false,
  ssl: false,
  pgvectorEnabled: true,
  heartbeatIntervalSeconds: 15,
}

const config = ref<RagDatabaseConfig>({ ...DEFAULT_RAG_DB_CONFIG })
const status = ref<RagDatabaseStatus>({
  state: 'unconfigured',
  engine: 'pgvector',
  checkedAt: Date.now(),
})
const saving = ref(false)
const testing = ref(false)

let boundBridge: MafBridge | null = null
let pollTimer: ReturnType<typeof setInterval> | null = null
let pollSubscribers = 0

export function bindRagBridge(bridge: MafBridge | null | undefined): void {
  if (bridge && bridge.isAvailable) {
    boundBridge = bridge
  }
}

async function refreshStatus(): Promise<RagDatabaseStatus | null> {
  if (!boundBridge?.isAvailable) return null
  try {
    const next = unwrapMaf(await boundBridge.invoke<RagDatabaseStatus>('Database.getStatus', {}))
    status.value = next
    return next
  } catch {
    return null
  }
}

async function loadAll(): Promise<void> {
  if (!boundBridge?.isAvailable) return
  try {
    const [cfg, st] = await Promise.all([
      boundBridge.invoke<RagDatabaseConfig>('Database.getConfig', {}),
      boundBridge.invoke<RagDatabaseStatus>('Database.getStatus', {}),
    ])
    config.value = unwrapMaf(cfg)
    status.value = unwrapMaf(st)
  } catch {
    // 保持默认状态，避免阻塞界面
  }
}

async function saveConfig(next: RagDatabaseConfig): Promise<RagDatabaseConfig | null> {
  if (!boundBridge?.isAvailable || saving.value) return null
  saving.value = true
  try {
    const saved = unwrapMaf(
      await boundBridge.invoke<RagDatabaseConfig>('Database.saveConfig', next)
    )
    config.value = saved
    // 保存后会触发后端重启长连接循环，短间隔拉取最新状态同步到设置页与底部 Dock
    setTimeout(() => void refreshStatus(), 250)
    setTimeout(() => void refreshStatus(), 1000)
    return saved
  } finally {
    saving.value = false
  }
}

async function testConnection(override: RagDatabaseConfig): Promise<RagDatabaseStatus> {
  if (!boundBridge?.isAvailable) {
    return {
      state: 'error',
      engine: override.engine,
      error: '仅在桌面端宿主环境下支持数据库连接探测',
      checkedAt: Date.now(),
    }
  }
  testing.value = true
  try {
    return unwrapMaf(await boundBridge.invoke<RagDatabaseStatus>('Database.test', override))
  } catch (err) {
    return {
      state: 'error',
      engine: override.engine,
      error: err instanceof Error ? err.message : String(err),
      checkedAt: Date.now(),
    }
  } finally {
    testing.value = false
  }
}

function subscribeStatusPolling(): () => void {
  pollSubscribers += 1
  if (!pollTimer) {
    pollTimer = setInterval(() => {
      void refreshStatus()
    }, 5_000)
  }
  return () => {
    pollSubscribers = Math.max(0, pollSubscribers - 1)
    if (pollSubscribers === 0 && pollTimer) {
      clearInterval(pollTimer)
      pollTimer = null
    }
  }
}

export function useRagDatabase(bridge?: MafBridge | null) {
  bindRagBridge(bridge)

  return {
    config: computed(() => config.value),
    status: computed(() => status.value),
    saving: computed(() => saving.value),
    testing: computed(() => testing.value),
    available: computed(() => Boolean(boundBridge?.isAvailable)),
    loadAll,
    refreshStatus,
    saveConfig,
    testConnection,
    subscribeStatusPolling,
  }
}
