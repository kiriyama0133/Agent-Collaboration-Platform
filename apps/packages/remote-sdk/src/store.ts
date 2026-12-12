import {
  createUnavailableStoreBridge,
  type StoreBridge,
  type StoreQueryRequest,
} from '@agent/platform'
import { useRemoteHost } from './hostContract'

/**
 * 把宿主的 SQL 通道变成 drizzle 能吃的 driver。
 *
 * 微应用自己定义 schema（`drizzle-orm/sqlite-core` + zod 校验）与仓储，宿主只负责执行：
 *
 * ```ts
 * const db = drizzle(createStoreProxy(useAppStore()), { schema })
 * await db.select().from(drafts).where(eq(drafts.conversationId, id))
 * ```
 *
 * 每个应用一个库文件，所以表名不需要前缀，也不会和别的应用撞。
 */
export interface StoreProxyRunResult {
  changes: number
}

type RowMode = 'array' | 'object'

type BatchItem =
  | { sql: string; params: unknown[]; method: 'all' | 'get'; rowMode: RowMode }
  | { sql: string; params: unknown[]; method: 'run'; rowMode?: undefined }

/* oxlint-disable no-explicit-any -- drizzle 对 get/all 有重载，只有 any 才能结构匹配 */
export interface StoreProxyExecutors {
  get(sql: string, params: any[], rowMode?: RowMode): Promise<any>
  all(sql: string, params: any[], rowMode?: RowMode): Promise<any>
  run(sql: string, params: any[]): Promise<StoreProxyRunResult>
  batch(items: BatchItem[]): Promise<any[]>
}
/* oxlint-enable no-explicit-any */

/** 微应用自己的库桥；在 setup 里取一次即可，`appId` 已由宿主绑定 */
export function useAppStore(): StoreBridge {
  return useRemoteHost()?.ipc.store ?? createUnavailableStoreBridge()
}

export function createStoreProxy(store: StoreBridge): StoreProxyExecutors {
  return {
    async get(sql, params, rowMode = 'array') {
      const data = await unwrap(store.query({ sql, params, method: 'get', rowMode }))
      const rows = data.rows ?? []
      return rowMode === 'object' ? rows[0] : (rows[0] as unknown[])
    },

    async all(sql, params, rowMode = 'array') {
      const data = await unwrap(store.query({ sql, params, method: 'all', rowMode }))
      return data.rows ?? []
    },

    async run(sql, params) {
      const data = await unwrap(store.query({ sql, params, method: 'run' }))
      return { changes: data.changes ?? 0 }
    },

    async batch(items) {
      // 一次 IPC 一个事务：drizzle 的 `db.batch()` 语义就是原子执行
      const results = await unwrap(store.batch(items.map(toRequest)))

      return results.map((data, index) => {
        const item = items[index]
        if (item.method === 'run') return { changes: data.changes ?? 0 }

        const rows = data.rows ?? []
        return item.method === 'get' ? rows[0] : rows
      })
    },
  }
}

/** 建表 / 迁移：DDL 必须幂等（`IF NOT EXISTS`），整批一个事务 */
export async function migrateAppStore(
  store: StoreBridge,
  statements: readonly string[]
): Promise<void> {
  await unwrap(store.migrate(statements))
}

function toRequest(item: BatchItem): StoreQueryRequest {
  return { sql: item.sql, params: item.params, method: item.method, rowMode: item.rowMode }
}

async function unwrap<T>(pending: Promise<{ ok: true; data: T } | { ok: false; error: { code: string; message: string } }>): Promise<T> {
  const result = await pending
  if (result.ok) return result.data

  throw new StoreAccessError(result.error.code, result.error.message)
}

/** 宿主拒绝 / 库不可用时抛出，调用方按 `code` 区分「没装桌面端」和「SQL 写错了」 */
export class StoreAccessError extends Error {
  constructor(
    readonly code: string,
    message: string
  ) {
    super(message)
    this.name = 'StoreAccessError'
  }
}
