export const DATABASE_ENGINES = [
  'postgresql',
  'mysql',
  'sqlite',
  'mongodb',
  'redis',
  'mssql',
] as const

export type DatabaseEngine = (typeof DATABASE_ENGINES)[number]

export const DATABASE_DEFAULT_PORTS: Record<DatabaseEngine, number> = {
  postgresql: 5432,
  mysql: 3306,
  sqlite: 0,
  mongodb: 27017,
  redis: 6379,
  mssql: 1433,
}

export interface DatabaseConfig {
  enabled: boolean
  engine: DatabaseEngine
  host: string
  port: number
  /** 数据库名称（SQLite 时为本地文件路径） */
  database: string
  username: string
  /** 渲染进程读到的永远是空串；仅提交新密码时非空传输给主进程 */
  password: string
  /** 主进程是否已保存加密后的密码 */
  hasPassword?: boolean
  ssl: boolean
  /** PostgreSQL 专属：是否启用并检测 pgvector 向量扩展 */
  pgvectorEnabled: boolean
  /** 长连接心跳检测间隔（秒），0 表示关闭定时心跳，默认 15 秒 */
  heartbeatIntervalSeconds: number
  maxConnections: number
}

export const DEFAULT_DATABASE_CONFIG: DatabaseConfig = {
  enabled: false,
  engine: 'postgresql',
  host: '127.0.0.1',
  port: 5432,
  database: 'postgres',
  username: 'postgres',
  password: '',
  hasPassword: false,
  ssl: false,
  pgvectorEnabled: true,
  heartbeatIntervalSeconds: 15,
  maxConnections: 10,
}

const DB_FIELD_MAX = 256

function cleanText(value: unknown, fallback: string): string {
  return typeof value === 'string' ? value.trim().slice(0, DB_FIELD_MAX) : fallback
}

function clampEngine(value: unknown): DatabaseEngine {
  return typeof value === 'string' && (DATABASE_ENGINES as readonly string[]).includes(value)
    ? (value as DatabaseEngine)
    : DEFAULT_DATABASE_CONFIG.engine
}

function clampPort(value: unknown, engine: DatabaseEngine): number {
  if (engine === 'sqlite') return 0
  if (typeof value !== 'number' || !Number.isFinite(value)) {
    return DATABASE_DEFAULT_PORTS[engine]
  }
  const rounded = Math.round(value)
  if (rounded < 1 || rounded > 65535) return DATABASE_DEFAULT_PORTS[engine]
  return rounded
}

function clampHeartbeatInterval(value: unknown): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) {
    return DEFAULT_DATABASE_CONFIG.heartbeatIntervalSeconds
  }
  const rounded = Math.round(value)
  if (rounded <= 0) return 0
  return Math.min(Math.max(rounded, 5), 300)
}

function clampMaxConnections(value: unknown): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) {
    return DEFAULT_DATABASE_CONFIG.maxConnections
  }
  return Math.min(Math.max(Math.round(value), 1), 100)
}

export function clampDatabaseConfig(input?: Partial<DatabaseConfig> | null): DatabaseConfig {
  const engine = clampEngine(input?.engine)
  const password = cleanText(input?.password, DEFAULT_DATABASE_CONFIG.password)
  return {
    enabled: typeof input?.enabled === 'boolean' ? input.enabled : DEFAULT_DATABASE_CONFIG.enabled,
    engine,
    host: cleanText(input?.host, DEFAULT_DATABASE_CONFIG.host),
    port: clampPort(input?.port, engine),
    database: cleanText(input?.database, DEFAULT_DATABASE_CONFIG.database),
    username: cleanText(input?.username, DEFAULT_DATABASE_CONFIG.username),
    password,
    hasPassword: typeof input?.hasPassword === 'boolean' ? input.hasPassword : password.length > 0,
    ssl: typeof input?.ssl === 'boolean' ? input.ssl : DEFAULT_DATABASE_CONFIG.ssl,
    pgvectorEnabled:
      typeof input?.pgvectorEnabled === 'boolean'
        ? input.pgvectorEnabled
        : DEFAULT_DATABASE_CONFIG.pgvectorEnabled,
    heartbeatIntervalSeconds: clampHeartbeatInterval(input?.heartbeatIntervalSeconds),
    maxConnections: clampMaxConnections(input?.maxConnections),
  }
}

export type DatabaseConnectionState =
  | 'unconfigured'
  | 'disconnected'
  | 'connecting'
  | 'connected'
  | 'error'

export interface DatabaseConnectionStatus {
  state: DatabaseConnectionState
  engine: DatabaseEngine
  host?: string
  port?: number
  database?: string
  serverVersion?: string | null
  pgvectorVersion?: string | null
  latencyMs?: number | null
  error?: string | null
  checkedAt: number
}

export interface DatabaseBridge {
  getStatus(): Promise<DatabaseConnectionStatus>
  test(override?: Partial<DatabaseConfig>): Promise<DatabaseConnectionStatus>
  reconnect(): Promise<DatabaseConnectionStatus>
  onStatusChange(listener: (status: DatabaseConnectionStatus) => void): () => void
}
