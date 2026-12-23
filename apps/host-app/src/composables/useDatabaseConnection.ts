import { computed, ref } from 'vue'
import {
  DEFAULT_DATABASE_CONFIG,
  type AppSettings,
  type DatabaseBridge,
  type DatabaseConfig,
  type DatabaseConnectionStatus,
  type DatabaseEngine,
  type SettingsBridge,
} from '@agent/platform'

export interface DatabaseEngineMeta {
  id: DatabaseEngine
  label: string
  shortLabel: string
  /** Devicon CDN 彩色品牌图标（支持离线回退到 Lucide Database 图标） */
  iconUrl: string
  defaultPort: number
  supportsPgvector?: boolean
  badge?: string
}

const DEVICON_BASE = 'https://cdn.jsdelivr.net/gh/devicons/devicon@latest/icons'

export const DATABASE_ENGINE_LIST: readonly DatabaseEngineMeta[] = [
  {
    id: 'postgresql',
    label: 'PostgreSQL',
    shortLabel: 'PostgreSQL',
    iconUrl: `${DEVICON_BASE}/postgresql/postgresql-original.svg`,
    defaultPort: 5432,
    supportsPgvector: true,
    badge: 'pgvector',
  },
  {
    id: 'mysql',
    label: 'MySQL',
    shortLabel: 'MySQL',
    iconUrl: `${DEVICON_BASE}/mysql/mysql-original.svg`,
    defaultPort: 3306,
  },
  {
    id: 'sqlite',
    label: 'SQLite',
    shortLabel: 'SQLite',
    iconUrl: `${DEVICON_BASE}/sqlite/sqlite-original.svg`,
    defaultPort: 0,
  },
  {
    id: 'mongodb',
    label: 'MongoDB',
    shortLabel: 'MongoDB',
    iconUrl: `${DEVICON_BASE}/mongodb/mongodb-original.svg`,
    defaultPort: 27017,
  },
  {
    id: 'redis',
    label: 'Redis',
    shortLabel: 'Redis',
    iconUrl: `${DEVICON_BASE}/redis/redis-original.svg`,
    defaultPort: 6379,
  },
  {
    id: 'mssql',
    label: 'SQL Server',
    shortLabel: 'MSSQL',
    iconUrl: `${DEVICON_BASE}/microsoftsqlserver/microsoftsqlserver-plain.svg`,
    defaultPort: 1433,
  },
] as const

export function getDatabaseEngineMeta(engine: DatabaseEngine): DatabaseEngineMeta {
  return DATABASE_ENGINE_LIST.find((item) => item.id === engine) ?? DATABASE_ENGINE_LIST[0]!
}

function getDesktopBridges(): { settings?: SettingsBridge; database?: DatabaseBridge } {
  if (typeof window === 'undefined') return {}
  const bridge = (
    window as { agentBridge?: { settings?: SettingsBridge; database?: DatabaseBridge } }
  ).agentBridge
  return { settings: bridge?.settings, database: bridge?.database }
}

const config = ref<DatabaseConfig>({ ...DEFAULT_DATABASE_CONFIG })
const status = ref<DatabaseConnectionStatus>({
  state: 'unconfigured',
  engine: DEFAULT_DATABASE_CONFIG.engine,
  checkedAt: Date.now(),
})
const loading = ref(false)
const saving = ref(false)
const testing = ref(false)

let initialized = false

async function init(): Promise<void> {
  if (initialized) return
  initialized = true

  const { settings, database } = getDesktopBridges()
  if (!settings || !database) return

  database.onStatusChange((next) => {
    status.value = next
  })

  loading.value = true
  try {
    const [appSettings, currentStatus] = await Promise.all([settings.get(), database.getStatus()])
    config.value = { ...appSettings.database }
    status.value = currentStatus
  } catch {
    // 保留默认状态，不阻塞界面渲染
  } finally {
    loading.value = false
  }
}

async function save(patch: Partial<DatabaseConfig>): Promise<DatabaseConfig | null> {
  const { settings } = getDesktopBridges()
  if (!settings || saving.value) return null

  saving.value = true
  try {
    const updated: AppSettings = await settings.update({
      database: { ...config.value, ...patch },
    })
    config.value = { ...updated.database }
    return config.value
  } finally {
    saving.value = false
  }
}

async function testConnection(
  override?: Partial<DatabaseConfig>
): Promise<DatabaseConnectionStatus> {
  const { database } = getDesktopBridges()
  if (!database) {
    return {
      state: 'error',
      engine: override?.engine ?? config.value.engine,
      error: '仅在桌面端宿主环境下支持数据库连接探测',
      checkedAt: Date.now(),
    }
  }

  testing.value = true
  try {
    return await database.test(override)
  } finally {
    testing.value = false
  }
}

async function reconnect(): Promise<DatabaseConnectionStatus | null> {
  const { database } = getDesktopBridges()
  if (!database) return null
  const next = await database.reconnect()
  status.value = next
  return next
}

export function useDatabaseConnection() {
  const available = computed(() => Boolean(getDesktopBridges().database))

  return {
    config: computed(() => config.value),
    status: computed(() => status.value),
    loading: computed(() => loading.value),
    saving: computed(() => saving.value),
    testing: computed(() => testing.value),
    available,
    init,
    save,
    testConnection,
    reconnect,
  }
}
