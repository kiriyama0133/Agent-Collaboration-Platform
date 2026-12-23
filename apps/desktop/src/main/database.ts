import { access } from 'node:fs/promises'
import net from 'node:net'
import { Client } from 'pg'
import {
  clampDatabaseConfig,
  type DatabaseConfig,
  type DatabaseConnectionStatus,
} from '@agent/platform'
import type { SettingsStore } from './settings'

export interface DatabaseHost {
  getStatus(): DatabaseConnectionStatus
  test(override?: Partial<DatabaseConfig>): Promise<DatabaseConnectionStatus>
  reconnect(): Promise<DatabaseConnectionStatus>
  dispose(): void
}

const CONNECT_TIMEOUT_MS = 5_000
const RECONNECT_BASE_MS = 2_000
const RECONNECT_MAX_MS = 30_000

function makeStatus(
  config: DatabaseConfig,
  patch: Partial<DatabaseConnectionStatus> & Pick<DatabaseConnectionStatus, 'state'>
): DatabaseConnectionStatus {
  return {
    engine: config.engine,
    host: config.host,
    port: config.port,
    database: config.database,
    serverVersion: null,
    pgvectorVersion: null,
    latencyMs: null,
    error: null,
    checkedAt: Date.now(),
    ...patch,
  }
}

function createPgClient(config: DatabaseConfig): Client {
  return new Client({
    host: config.host,
    port: config.port,
    database: config.database,
    user: config.username,
    password: config.password,
    ssl: config.ssl ? { rejectUnauthorized: false } : undefined,
    connectionTimeoutMillis: CONNECT_TIMEOUT_MS,
    keepAlive: true,
    keepAliveInitialDelayMillis: 10_000,
  })
}

async function inspectPgMetadata(
  client: Client,
  config: DatabaseConfig,
  latencyMs: number
): Promise<DatabaseConnectionStatus> {
  const verRes = await client.query<{ version: string }>('SELECT version()')
  const raw = verRes.rows[0]?.version ?? ''
  const serverVersion = raw.match(/PostgreSQL\s+[\d.]+/i)?.[0] ?? (raw.slice(0, 48) || 'PostgreSQL')

  let pgvectorVersion: string | null = null
  try {
    const ext = await client.query<{ extversion: string }>(
      "SELECT extversion FROM pg_extension WHERE extname = 'vector'"
    )
    pgvectorVersion = ext.rows[0]?.extversion ?? null
  } catch {
    pgvectorVersion = null
  }

  const warning =
    config.pgvectorEnabled && !pgvectorVersion
      ? '已连接 PostgreSQL，但当前库尚未启用 pgvector 扩展（可执行 CREATE EXTENSION vector;）'
      : null

  return makeStatus(config, {
    state: 'connected',
    serverVersion,
    pgvectorVersion,
    latencyMs,
    error: warning,
  })
}

function probeTcpSocket(host: string, port: number, timeoutMs: number): Promise<number> {
  return new Promise((resolve, reject) => {
    const started = Date.now()
    const socket = net.createConnection({ host, port })
    let settled = false
    const finish = (err?: Error) => {
      if (settled) return
      settled = true
      socket.destroy()
      if (err) reject(err)
      else resolve(Date.now() - started)
    }
    socket.setTimeout(timeoutMs, () => finish(new Error(`TCP 连接超时（${timeoutMs}ms）`)))
    socket.once('connect', () => finish())
    socket.once('error', (err) => finish(err))
  })
}

async function probeOnce(config: DatabaseConfig): Promise<DatabaseConnectionStatus> {
  if (!config.enabled) return makeStatus(config, { state: 'unconfigured' })

  if (config.engine === 'postgresql') {
    const started = Date.now()
    const client = createPgClient(config)
    try {
      await client.connect()
      return await inspectPgMetadata(client, config, Date.now() - started)
    } catch (err) {
      return makeStatus(config, {
        state: 'error',
        latencyMs: Date.now() - started,
        error: err instanceof Error ? err.message : String(err),
      })
    } finally {
      await client.end().catch(() => undefined)
    }
  }

  if (config.engine === 'sqlite') {
    const started = Date.now()
    if (!config.database) {
      return makeStatus(config, { state: 'error', error: '请填写 SQLite 数据库文件路径' })
    }
    try {
      await access(config.database)
      return makeStatus(config, {
        state: 'connected',
        serverVersion: 'SQLite',
        latencyMs: Date.now() - started,
      })
    } catch (err) {
      return makeStatus(config, {
        state: 'error',
        error: err instanceof Error ? err.message : String(err),
      })
    }
  }

  try {
    const latencyMs = await probeTcpSocket(config.host, config.port, CONNECT_TIMEOUT_MS)
    return makeStatus(config, {
      state: 'connected',
      serverVersion: `${config.engine.toUpperCase()} (TCP 可达)`,
      latencyMs,
    })
  } catch (err) {
    return makeStatus(config, {
      state: 'error',
      error: err instanceof Error ? err.message : String(err),
    })
  }
}

/**
 * 桌面端单长连接 + 定时心跳 + 指数退避重连：
 * - PostgreSQL 维持一条常驻 `pg.Client` 长连接，定时 `SELECT 1` 保活并实时感知断线；
 * - 其余引擎按同一心跳周期探测可达性；配置变更或退出时按 epoch 自动废止旧连接与定时器。
 */
export function createDatabaseHost(
  settings: SettingsStore,
  emitStatus: (status: DatabaseConnectionStatus) => void
): DatabaseHost {
  let pgClient: Client | null = null
  let timer: NodeJS.Timeout | null = null
  let epoch = 0
  let reconnectAttempt = 0
  let disposed = false

  const initial = settings.databaseSecret()
  let currentStatus = makeStatus(initial, {
    state: initial.enabled ? 'disconnected' : 'unconfigured',
  })

  function publish(next: DatabaseConnectionStatus): DatabaseConnectionStatus {
    currentStatus = next
    emitStatus(next)
    return next
  }

  function clearTimer(): void {
    if (timer) {
      clearTimeout(timer)
      timer = null
    }
  }

  async function closePgClient(): Promise<void> {
    const old = pgClient
    pgClient = null
    if (!old) return
    old.removeAllListeners()
    await old.end().catch(() => undefined)
  }

  function scheduleHeartbeat(myEpoch: number, config: DatabaseConfig): void {
    clearTimer()
    if (disposed || myEpoch !== epoch || config.heartbeatIntervalSeconds <= 0) return

    timer = setTimeout(async () => {
      if (disposed || myEpoch !== epoch) return

      if (config.engine === 'postgresql') {
        if (!pgClient) {
          scheduleReconnect(myEpoch, config)
          return
        }
        const started = Date.now()
        try {
          await pgClient.query('SELECT 1')
          if (myEpoch !== epoch) return
          publish({
            ...currentStatus,
            state: 'connected',
            latencyMs: Date.now() - started,
            checkedAt: Date.now(),
          })
          scheduleHeartbeat(myEpoch, config)
        } catch (err) {
          if (myEpoch !== epoch) return
          await closePgClient()
          publish(
            makeStatus(config, {
              state: 'error',
              error: `心跳检测失败：${err instanceof Error ? err.message : String(err)}`,
            })
          )
          scheduleReconnect(myEpoch, config)
        }
        return
      }

      const next = await probeOnce(config)
      if (myEpoch !== epoch) return
      publish(next)
      if (next.state === 'connected') scheduleHeartbeat(myEpoch, config)
      else scheduleReconnect(myEpoch, config)
    }, config.heartbeatIntervalSeconds * 1000)
  }

  function scheduleReconnect(myEpoch: number, config: DatabaseConfig): void {
    clearTimer()
    if (disposed || myEpoch !== epoch || !config.enabled) return
    reconnectAttempt += 1
    const delayMs = Math.min(RECONNECT_BASE_MS * 2 ** (reconnectAttempt - 1), RECONNECT_MAX_MS)
    timer = setTimeout(() => {
      if (!disposed && myEpoch === epoch) void connect(myEpoch, config)
    }, delayMs)
  }

  async function connect(myEpoch: number, config: DatabaseConfig): Promise<DatabaseConnectionStatus> {
    await closePgClient()
    clearTimer()

    if (!config.enabled) {
      reconnectAttempt = 0
      return publish(makeStatus(config, { state: 'unconfigured' }))
    }

    publish(makeStatus(config, { state: 'connecting' }))

    if (config.engine !== 'postgresql') {
      const next = await probeOnce(config)
      if (myEpoch !== epoch) return currentStatus
      publish(next)
      if (next.state === 'connected') {
        reconnectAttempt = 0
        scheduleHeartbeat(myEpoch, config)
      } else {
        scheduleReconnect(myEpoch, config)
      }
      return next
    }

    const started = Date.now()
    const client = createPgClient(config)
    try {
      await client.connect()
      if (disposed || myEpoch !== epoch) {
        await client.end().catch(() => undefined)
        return currentStatus
      }

      const next = await inspectPgMetadata(client, config, Date.now() - started)
      if (disposed || myEpoch !== epoch) {
        await client.end().catch(() => undefined)
        return currentStatus
      }

      pgClient = client
      reconnectAttempt = 0

      // 监听后台连接异常与意外断开，无需等到下次心跳即可立刻感知
      const handleDrop = (reason: string) => {
        if (disposed || myEpoch !== epoch || pgClient !== client) return
        void closePgClient()
        publish(makeStatus(config, { state: 'error', error: reason }))
        scheduleReconnect(myEpoch, config)
      }
      client.on('error', (err) => handleDrop(`连接中断：${err.message}`))
      client.on('end', () => handleDrop('数据库服务端关闭了连接'))

      publish(next)
      scheduleHeartbeat(myEpoch, config)
      return next
    } catch (err) {
      await client.end().catch(() => undefined)
      if (myEpoch !== epoch) return currentStatus
      const failed = makeStatus(config, {
        state: 'error',
        latencyMs: Date.now() - started,
        error: err instanceof Error ? err.message : String(err),
      })
      publish(failed)
      scheduleReconnect(myEpoch, config)
      return failed
    }
  }

  async function reconnect(): Promise<DatabaseConnectionStatus> {
    epoch += 1
    reconnectAttempt = 0
    return connect(epoch, settings.databaseSecret())
  }

  async function test(override?: Partial<DatabaseConfig>): Promise<DatabaseConnectionStatus> {
    const base = settings.databaseSecret()
    const merged = clampDatabaseConfig({
      ...base,
      ...override,
      enabled: true,
      password:
        override?.password && override.password.trim().length > 0
          ? override.password.trim()
          : base.password,
    })
    return probeOnce(merged)
  }

  const unsubscribe = settings.onDatabaseChange(() => {
    void reconnect()
  })

  if (initial.enabled) {
    void reconnect()
  }

  return {
    getStatus: () => currentStatus,
    test,
    reconnect,
    dispose: () => {
      disposed = true
      epoch += 1
      clearTimer()
      unsubscribe()
      void closePgClient()
    },
  }
}
