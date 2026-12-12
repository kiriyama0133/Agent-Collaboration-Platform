import { computed, onBeforeUnmount, watch, type Ref } from 'vue'
import { useChatStore } from '../stores/chatStore'
import { loadDraft, saveDraft } from '../db/drafts'

/** 停止输入多久后落库：每个字符一次 IPC 没有意义，切会话/关窗口才会漏 */
const SAVE_DELAY_MS = 400

/**
 * 把输入框和会话绑定：切到哪个会话就装哪个会话的草稿，边打边存。
 * 这是微应用自己的 SQLite 用法示例——schema 在 `db/schema.ts`，宿主只执行 SQL。
 */
export function useDraftPersistence(inputPrompt: Ref<string>): void {
  const chatStore = useChatStore()
  const conversationId = computed(() => chatStore.activeConversationId)

  let timer: ReturnType<typeof setTimeout> | null = null

  function flush(): void {
    if (timer) clearTimeout(timer)
    timer = null

    const id = conversationId.value
    if (id) void saveDraft(id, inputPrompt.value)
  }

  watch(
    conversationId,
    async (id) => {
      // 切走前先存旧的，否则最后一次输入随切换丢掉
      flush()
      inputPrompt.value = id ? await loadDraft(id) : ''
    },
    { immediate: true }
  )

  watch(inputPrompt, () => {
    if (timer) clearTimeout(timer)
    timer = setTimeout(flush, SAVE_DELAY_MS)
  })

  onBeforeUnmount(flush)
}
