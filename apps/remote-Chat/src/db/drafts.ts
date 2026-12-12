import { eq } from 'drizzle-orm'
import { openChatDatabase } from './index'
import { drafts, draftSchema } from './schema'

/**
 * 输入框草稿：按会话存，切走再切回来还在。
 * 读失败返回空串、写失败静默——草稿是锦上添花，不能因为库不可用把发送拦下来。
 */
export async function loadDraft(conversationId: string): Promise<string> {
  try {
    const db = await openChatDatabase()
    const [row] = await db
      .select()
      .from(drafts)
      .where(eq(drafts.conversationId, conversationId))
      .limit(1)

    return row ? draftSchema.parse(row).content : ''
  } catch {
    return ''
  }
}

export async function saveDraft(conversationId: string, content: string): Promise<void> {
  try {
    const record = draftSchema.parse({ conversationId, content, updatedAt: Date.now() })
    const db = await openChatDatabase()

    if (record.content.length === 0) {
      await db.delete(drafts).where(eq(drafts.conversationId, record.conversationId))
      return
    }

    await db
      .insert(drafts)
      .values(record)
      .onConflictDoUpdate({
        target: drafts.conversationId,
        set: { content: record.content, updatedAt: record.updatedAt },
      })
  } catch {
    // 草稿丢失不影响这一轮对话，忽略
  }
}
