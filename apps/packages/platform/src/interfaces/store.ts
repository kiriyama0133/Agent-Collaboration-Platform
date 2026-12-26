import type { StoreQueryData, StoreQueryRequest, StoreResult } from '../contracts/store'

/** 渲染进程 / 微应用可用的通用 SQLite 通道（appId 在宿主侧绑定） */
export interface StoreBridge {
  readonly isAvailable: boolean
  readonly appId: string | null
  query(request: StoreQueryRequest): Promise<StoreResult<StoreQueryData>>
  batch(items: readonly StoreQueryRequest[]): Promise<StoreResult<StoreQueryData[]>>
  migrate(statements: readonly string[]): Promise<StoreResult<void>>
}

/** 供宿主侧绑定 appId 的底层传输接口 */
export interface BoundStoreTransport {
  query(appId: string, request: StoreQueryRequest): Promise<StoreResult<StoreQueryData>>
  batch(appId: string, items: readonly StoreQueryRequest[]): Promise<StoreResult<StoreQueryData[]>>
  migrate(appId: string, statements: readonly string[]): Promise<StoreResult<void>>
}
