import { z } from 'zod'
import { integer, sqliteTable, text } from 'drizzle-orm/sqlite-core'

/**
 * Chat 自己的库（`<userData>/stores/remote-chat.db`）。表结构只属于这个应用：
 * 宿主只执行 SQL，不认识 `drafts`。
 */
export const drafts = sqliteTable('drafts', {
  conversationId: text('conversation_id').primaryKey(),
  content: text('content').notNull(),
  updatedAt: integer('updated_at').notNull(),
})

/** 进出库都要过一遍：drizzle 只保证类型，不保证行里真的是这些值 */
export const draftSchema = z.object({
  conversationId: z.string().min(1),
  content: z.string(),
  updatedAt: z.number().int().nonnegative(),
})
