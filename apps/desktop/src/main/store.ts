import { DatabaseSync } from 'node:sqlite'
import { mkdirSync } from 'node:fs'
import { join } from 'node:path'
import {
  STORE_APP_ID_PATTERN,
  type StoreQueryData,
  type StoreQueryRequest,
  type StoreResult,
} from '@agent/platform'

/**
 * 多库宿主：每个使用方一个 `<rootDir>/<appId>.db`，宿主只负责执行 SQL。
 *
 * 表结构、迁移、仓储都在使用方那一侧——maf（.NET）自己带 DDL，微应用在自己包里用
 * drizzle + zod 定义。宿主完全不认识 conversations 这类具体业务表。
 *
 * `node:sqlite` 是同步 API，同一连接上并发调用会互相打断事务。所以每个库一条串行队列：
 * 调用顺序即执行顺序，drizzle 的 BEGIN/COMMIT 才能跨多次 IPC 正确配对。
 */
export interface AppStoreHost {
  query(appId: string, request: StoreQueryRequest): Promise<StoreResult<StoreQueryData>>
  /** 多条语句在同一事务里按序执行，返回与入参一一对应 */
  batch(appId: string, items: readonly StoreQueryRequest[]): Promise<StoreResult<StoreQueryData[]>>
  /** DDL 必须幂等；整批一个事务，中途失败全部回滚 */
  migrate(appId: string, statements: readonly string[]): Promise<StoreResult<void>>
  closeAll(): void
}

interface Entry {
  db: DatabaseSync
  /** 串行队列的尾；每个操作都接在它后面 */
  tail: Promise<unknown>
}

export function createAppStoreHost(rootDir: string): AppStoreHost {
  const entries = new Map<string, Entry>()
  const storesDir = join(rootDir, 'stores')
  mkdirSync(storesDir, { recursive: true })

  function entryOf(appId: string): Entry {
    const existing = entries.get(appId)
    if (existing) return existing

    const db = new DatabaseSync(join(storesDir, `${appId}.db`))
    db.exec('PRAGMA journal_mode = WAL')
    db.exec('PRAGMA foreign_keys = ON')
    db.exec('PRAGMA busy_timeout = 5000')

    const entry: Entry = { db, tail: Promise.resolve() }
    entries.set(appId, entry)
    return entry
  }

  /** 排队执行：前一操作失败不影响后一操作，所以只接 `finally` 不接 `catch` */
  function enqueue<T>(appId: string, run: (db: DatabaseSync) => T): Promise<T> {
    const entry = entryOf(appId)
    const next = entry.tail.then(() => run(entry.db)).finally(() => undefined)
    entry.tail = next.catch(() => undefined)
    return next
  }

  return {
    async query(appId, request) {
      return guard(appId, async () =>
        ok(await enqueue(appId, (db) => execute(db, request)))
      )
    },

    async batch(appId, items) {
      return guard(appId, async () => {
        if (items.length === 0) return ok([])

        return ok(
          await enqueue(appId, (db) => {
            db.exec('BEGIN')
            try {
              const results = items.map((item) => execute(db, item))
              db.exec('COMMIT')
              return results
            } catch (error) {
              db.exec('ROLLBACK')
              throw error
            }
          })
        )
      })
    },

    async migrate(appId, statements) {
      return guard(appId, async () => {
        await enqueue(appId, (db) => {
          db.exec('BEGIN')
          try {
            for (const statement of statements) db.exec(statement)
            db.exec('COMMIT')
          } catch (error) {
            db.exec('ROLLBACK')
            throw error
          }
        })

        return ok(undefined)
      })
    },

    closeAll() {
      for (const entry of entries.values()) {
        try {
          entry.db.close()
        } catch {
          // 已经关掉的连接再关一次只是空转，不需要上报
        }
      }

      entries.clear()
    },
  }
}

function execute(db: DatabaseSync, request: StoreQueryRequest): StoreQueryData {
  const statement = db.prepare(request.sql)
  const params = normalizeParams(request.params)

  if (request.rowMode === 'array') setReturnArrays(statement)

  switch (request.method ?? 'all') {
    case 'run': {
      const result = statement.run(...params)
      return { changes: Number(result.changes) }
    }
    case 'get': {
      const row = statement.get(...params)
      return { rows: row === undefined ? [] : [row] }
    }
    default:
      return { rows: statement.all(...params) }
  }
}

/** `node:sqlite` 只认 null / number / bigint / string / Uint8Array；布尔与 undefined 必须转 */
function normalizeParams(params: readonly unknown[] | undefined): Array<string | number | bigint | null | Uint8Array> {
  if (!params) return []

  return params.map((value) => {
    if (value === undefined || value === null) return null
    if (typeof value === 'boolean') return value ? 1 : 0
    if (value instanceof Date) return value.toISOString()
    if (typeof value === 'object' && !(value instanceof Uint8Array)) return JSON.stringify(value)
    return value as string | number | bigint | Uint8Array
  })
}

/**
 * drizzle 的 proxy driver 默认要二维数组。`setReturnArrays` 在 Node 22.11+ 才有，
 * 缺失时退回 `Object.values`——node:sqlite 的行对象键序就是列顺序。
 */
function setReturnArrays(statement: ReturnType<DatabaseSync['prepare']>): void {
  const configurable = statement as { setReturnArrays?: (enabled: boolean) => void }
  configurable.setReturnArrays?.(true)
}

async function guard<T>(appId: string, run: () => Promise<StoreResult<T>>): Promise<StoreResult<T>> {
  if (!STORE_APP_ID_PATTERN.test(appId)) {
    return { ok: false, error: { code: 'store_bad_app_id', message: `非法的库标识：${appId}` } }
  }

  try {
    return await run()
  } catch (error) {
    return {
      ok: false,
      error: { code: 'store_failed', message: error instanceof Error ? error.message : String(error) },
    }
  }
}

function ok<T>(data: T): StoreResult<T> {
  return { ok: true, data }
}
