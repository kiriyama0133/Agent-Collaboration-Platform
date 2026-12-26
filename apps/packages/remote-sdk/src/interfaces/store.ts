export interface StoreProxyRunResult {
  changes: number
}

export type StoreProxyRowMode = 'array' | 'object'

export type StoreProxyBatchItem =
  | { sql: string; params: unknown[]; method: 'all' | 'get'; rowMode: StoreProxyRowMode }
  | { sql: string; params: unknown[]; method: 'run'; rowMode?: undefined }

/* oxlint-disable no-explicit-any -- drizzle 对 get/all 有重载，只有 any 才能结构匹配 */
export interface StoreProxyExecutors {
  get(sql: string, params: any[], rowMode?: StoreProxyRowMode): Promise<any>
  all(sql: string, params: any[], rowMode?: StoreProxyRowMode): Promise<any>
  run(sql: string, params: any[]): Promise<StoreProxyRunResult>
  batch(items: StoreProxyBatchItem[]): Promise<any[]>
}
/* oxlint-enable no-explicit-any */
