import {
  createUnavailableStoreBridge,
  type StoreBridge,
  type StoreQueryRequest,
} from '@agent/platform'
import { useRemoteHost } from '../host/context'
import type { StoreProxyBatchItem, StoreProxyExecutors } from '../interfaces/store'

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

function toRequest(item: StoreProxyBatchItem): StoreQueryRequest {
  return { sql: item.sql, params: item.params, method: item.method, rowMode: item.rowMode }
}

async function unwrap<T>(
  pending: Promise<{ ok: true; data: T } | { ok: false; error: { code: string; message: string } }>
): Promise<T> {
  const result = await pending
  if (result.ok) return result.data

  throw new StoreAccessError(result.error.code, result.error.message)
}

export class StoreAccessError extends Error {
  constructor(
    readonly code: string,
    message: string
  ) {
    super(message)
    this.name = 'StoreAccessError'
  }
}
