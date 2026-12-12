import { drizzle } from 'drizzle-orm/sqlite-proxy'
import { createStoreProxy, migrateAppStore, useAppStore } from '@kiriyama-agent/remote-sdk'

/**
 * 建表与仓储的入口。DDL 必须幂等——宿主每次启动都可能在任意时刻执行到它。
 * 库名、表名、迁移版本全在本应用这边，宿主和别的应用都看不到。
 */
const DDL = [
  `
  CREATE TABLE IF NOT EXISTS drafts (
    conversation_id TEXT PRIMARY KEY NOT NULL,
    content TEXT NOT NULL,
    updated_at INTEGER NOT NULL
  )
  `,
]

function create() {
  // 不用 `db.query.*`，所以不传 relations：表直接从 schema 模块导入就够
  return drizzle(createStoreProxy(useAppStore()))
}

export type ChatDatabase = ReturnType<typeof create>

let opening: Promise<ChatDatabase> | null = null

/** 微应用在 setup 里调一次；失败不缓存，下次调用还能重试 */
export function openChatDatabase(): Promise<ChatDatabase> {
  if (!opening) {
    opening = migrateAppStore(useAppStore(), DDL)
      .then(create)
      .catch((error: unknown) => {
        opening = null
        throw error
      })
  }

  return opening
}
