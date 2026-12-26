import type { BoundStoreTransport, StoreBridge } from '../interfaces/store'

const UNAVAILABLE_QUERY = async () => ({
  ok: false as const,
  error: { code: 'store_unavailable', message: '当前环境没有桌面数据库' },
})

/** web 端的空实现：调用方不需要先判平台，错误会走它们已有的错误路径 */
export function createUnavailableStoreBridge(appId: string | null = null): StoreBridge {
  return {
    isAvailable: false,
    appId,
    query: UNAVAILABLE_QUERY,
    batch: UNAVAILABLE_QUERY,
    migrate: UNAVAILABLE_QUERY,
  }
}

/** 已绑定应用的桥：微应用从宿主上下文拿到它，永远不用自己传 appId */
export function createBoundStoreBridge(
  appId: string,
  transport: BoundStoreTransport
): StoreBridge {
  return {
    isAvailable: true,
    appId,
    query: (request) => transport.query(appId, request),
    batch: (items) => transport.batch(appId, items),
    migrate: (statements) => transport.migrate(appId, statements),
  }
}
