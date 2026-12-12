/**
 * 宿主 SQLite 的通用通道。
 *
 * 宿主（Electron 主进程）只做三件事：给每个调用方分一个库文件、按顺序执行 SQL、把结果原样返回。
 * 它不认识任何表——表结构、迁移、仓储全部归使用方：
 * 进程内的 maf 用自己的 DDL 建自己的表，扩展微应用在自己包里用 drizzle + zod 定义 schema。
 *
 * 每个应用一个 `<userData>/stores/<appId>.db`。`appId` 由宿主侧绑定，微应用拿到的桥已经绑定好，
 * 不需要也不允许自己传。
 */

export type StoreMethod = 'all' | 'get' | 'run'

/** `object` 返回行对象；`array` 返回按列顺序排列的数组，drizzle 的 proxy driver 要后者 */
export type StoreRowMode = 'object' | 'array'

export interface StoreQueryRequest {
  sql: string
  params?: readonly unknown[]
  /** 默认 `all` */
  method?: StoreMethod
  /** 默认 `object` */
  rowMode?: StoreRowMode
}

export interface StoreQueryData {
  /** `all` / `get` 才有；`get` 无行时为空数组 */
  rows?: unknown[]
  /** `run` 才有 */
  changes?: number
}

export type StoreResult<T = unknown> =
  | { ok: true; data: T }
  | { ok: false; error: { code: string; message: string } }

/** 渲染进程 / 微应用可用的通道。`appId` 在宿主侧绑定 */
export interface StoreBridge {
  /** 桌面端为 true；纯浏览器为 false，所有调用回 `store_unavailable` */
  readonly isAvailable: boolean
  /** 绑定到哪个应用的库，仅用于诊断展示 */
  readonly appId: string | null
  query(request: StoreQueryRequest): Promise<StoreResult<StoreQueryData>>
  /** 多条语句在同一事务里按序执行，返回与入参一一对应 */
  batch(items: readonly StoreQueryRequest[]): Promise<StoreResult<StoreQueryData[]>>
  /** 建表 / 迁移：DDL 必须幂等，同一事务内执行 */
  migrate(statements: readonly string[]): Promise<StoreResult<void>>
}

/** 主进程 / preload 共用的通道名；全部是 invoke，`appId` 作为第一个参数显式传递 */
export const STORE_CHANNELS = {
  query: 'agent:store:query',
  batch: 'agent:store:batch',
  migrate: 'agent:store:migrate',
} as const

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

const UNAVAILABLE_QUERY = async () => ({
  ok: false as const,
  error: { code: 'store_unavailable', message: '当前环境没有桌面数据库' },
})

/** 已绑定应用的桥：微应用从宿主上下文拿到它，永远不用自己传 appId */
export interface BoundStoreTransport {
  query(appId: string, request: StoreQueryRequest): Promise<StoreResult<StoreQueryData>>
  batch(appId: string, items: readonly StoreQueryRequest[]): Promise<StoreResult<StoreQueryData[]>>
  migrate(appId: string, statements: readonly string[]): Promise<StoreResult<void>>
}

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

/** appId 会直接拼进文件名：只放行安全字符，`..` 之类的路径穿越在入口就死掉 */
export const STORE_APP_ID_PATTERN = /^[a-z0-9][a-z0-9_-]{0,63}$/i
