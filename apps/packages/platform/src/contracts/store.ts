/**
 * 通用应用私有 SQLite 通道数据契约与通道常量（纯模型，无桥接接口）。
 */

export type StoreMethod = 'all' | 'get' | 'run'

export type StoreRowMode = 'object' | 'array'

export interface StoreQueryRequest {
  sql: string
  params?: readonly unknown[]
  method?: StoreMethod
  rowMode?: StoreRowMode
}

export interface StoreQueryData {
  rows?: unknown[]
  changes?: number
}

export type StoreResult<T = unknown> =
  | { ok: true; data: T }
  | { ok: false; error: { code: string; message: string } }

export const STORE_CHANNELS = {
  query: 'agent:store:query',
  batch: 'agent:store:batch',
  migrate: 'agent:store:migrate',
} as const

/** appId 会直接拼进文件名：只放行安全字符，拦截路径穿越 */
export const STORE_APP_ID_PATTERN = /^[a-z0-9][a-z0-9_-]{0,63}$/i
