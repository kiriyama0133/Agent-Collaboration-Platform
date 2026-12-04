import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { globalStore } from '@agent/app-state'
import {
  DEFAULT_AGENT_ID,
  createConversation as createConversationApi,
  deleteConversation as deleteConversationApi,
  fetchMessages,
  renameConversation as renameConversationApi,
  setConversationPinned as setConversationPinnedApi,
  streamChat,
  type ChatStreamEvent,
} from '@agent/api-client'
import { useI18n } from '@agent/locales'
import { toAgentSteps, useChatStore, type ChatMessage } from '../stores/chatStore'
import { ensureConnection } from '../services/chatHub'
import { describeServerError, notifyError } from '../services/notify'

/** 骨架屏最短展示时长，避免命中本地缓存时一闪而过 */
const MIN_LOADING_MS = 200

/** 会话切换的请求序号，用来丢弃过期响应 */
let loadToken = 0

/**
 * 聊天会话 Composable
 * 全局状态（登录用户、主题、语言）来自 `@agent/app-state` 单例；
 * 会话与消息属于本应用内部状态，走 `useChatStore()`。
 */
export function useChatSession() {
  const chatStore = useChatStore()
  // storeToRefs 而不是取 store.xxx 的值：setMessages 会整体替换数组，
  // 提前取到的旧引用从此不再更新，视图就会「发送了但没反应」。
  const storeRefs = storeToRefs(chatStore)
  const { t, te } = useI18n()
  const inputPrompt = ref('')
  let activeAbort: AbortController | null = null

  function stopStreaming() {
    activeAbort?.abort()
  }

  const currentUser = computed(() => globalStore.user)
  const currentTheme = computed(() => globalStore.theme)
  const currentLocale = computed(() => globalStore.locale)

  /** 服务端给的 code 优先走本地化，没收录才用后端兜底文案 */
  function resolveErrorText(event: ChatStreamEvent): string {
    if (event.code) {
      const key = `errorCodes.${event.code}`
      if (te(key)) return t(key)
    }

    return event.message ?? t('chat.sendFailed')
  }

  /**
   * 切换会话：立刻清空旧内容并进入骨架屏，再拉历史。
   * `loadToken` 用来丢弃过期响应——快速连点时后到的旧结果不能覆盖当前会话。
   */
  async function openConversation(conversationId: string) {
    const token = ++loadToken
    chatStore.selectConversation(conversationId)
    chatStore.setMessages([])
    chatStore.isLoadingMessages = true

    const startedAt = performance.now()

    try {
      const connection = await ensureConnection()
      const history = await fetchMessages(connection, conversationId)
      if (token !== loadToken) return

      chatStore.setMessages(
        history.map<ChatMessage>((message) => ({
          id: message.id,
          role: message.role === 'assistant' ? 'assistant' : 'user',
          content: message.text,
          status: 'done',
          phase: 'finished',
          steps: toAgentSteps(message.steps),
          usage: message.usage ?? undefined,
          startedAt: Date.parse(message.createdAt) || Date.now(),
        }))
      )
    } catch (error) {
      if (token === loadToken) notifyError(t('chat.loadMessagesFailed'), error)
    } finally {
      const remaining = MIN_LOADING_MS - (performance.now() - startedAt)
      if (remaining > 0) await new Promise((resolve) => setTimeout(resolve, remaining))
      if (token === loadToken) chatStore.isLoadingMessages = false
    }
  }

  /** `clearHistory=false` 用于发送消息时按需建会话，避免清掉刚上屏的气泡 */
  async function createConversation(clearHistory = true): Promise<string | null> {
    try {
      const connection = await ensureConnection()
      const conversationId = await createConversationApi(
        connection,
        t('chat.newConversation'),
        DEFAULT_AGENT_ID
      )
      chatStore.upsertConversation({
        id: conversationId,
        title: t('chat.newConversation'),
        isPinned: false,
        lastSequence: 0,
        updatedAt: new Date().toISOString(),
      })
      chatStore.selectConversation(conversationId)
      if (clearHistory) chatStore.setMessages([])
      return conversationId
    } catch (error) {
      notifyError(t('chat.createFailed'), error)
      return null
    }
  }

  async function deleteConversation(conversationId: string) {
    try {
      const connection = await ensureConnection()
      await deleteConversationApi(connection, conversationId)
      chatStore.removeConversation(conversationId)
      chatStore.setMessages([])

      const nextId = chatStore.activeConversationId
      if (nextId) {
        await openConversation(nextId)
      }
    } catch (error) {
      notifyError(t('chat.deleteFailed'), error)
    }
  }

  /**
   * 先本地回显再落库：列表里的即时反馈比等一次往返重要，失败时滚回原文并提示。
   */
  async function renameConversation(conversationId: string, title: string) {
    const previous = chatStore.conversations.find((item) => item.id === conversationId)?.title
    if (previous === undefined || previous === title) return

    chatStore.patchConversation(conversationId, { title })

    try {
      const connection = await ensureConnection()
      const saved = await renameConversationApi(connection, conversationId, title)
      chatStore.patchConversation(conversationId, { title: saved })
    } catch (error) {
      chatStore.patchConversation(conversationId, { title: previous })
      notifyError(t('chat.renameFailed'), error)
    }
  }

  async function setPinned(conversationId: string, pinned: boolean) {
    const current = chatStore.conversations.find((item) => item.id === conversationId)
    if (!current || current.isPinned === pinned) return

    // 先存旧值：patch 改的就是同一个对象，回滚时再读 current 拿到的已经是新状态
    const previous = current.isPinned
    chatStore.patchConversation(conversationId, { isPinned: pinned })

    try {
      const connection = await ensureConnection()
      const saved = await setConversationPinnedApi(connection, conversationId, pinned)
      chatStore.patchConversation(conversationId, { isPinned: saved })
    } catch (error) {
      chatStore.patchConversation(conversationId, { isPinned: previous })
      notifyError(t('chat.pinFailed'), error)
    }
  }

  /**
   * 先上屏再建连：用户气泡与 pending 的助手气泡立刻出现，
   * 后面的失败只影响状态提示，不会出现「点了发送毫无反应」。
   */
  async function sendMessage() {
    const text = inputPrompt.value.trim()
    if (!text || chatStore.isSending) return

    inputPrompt.value = ''
    chatStore.appendUserMessage(text)
    const assistantId = chatStore.beginAssistantMessage()
    const controller = new AbortController()
    activeAbort = controller
    chatStore.isSending = true

    try {
      const connection = await ensureConnection()
      if (controller.signal.aborted) return

      const conversationId = chatStore.activeConversationId ?? (await createConversation(false))
      if (!conversationId) {
        chatStore.removeMessage(assistantId)
        return
      }
      if (controller.signal.aborted) return

      // 事件流驱动状态机：思考 → 生成 → 工具 → 收尾，前端不再解析纯文本
      for await (const event of streamChat(connection, conversationId, text, null, [], [], controller.signal)) {
        if (controller.signal.aborted) break
        if (event.event === 'error') {
          chatStore.failAssistantMessage(assistantId, resolveErrorText(event))
          return
        }

        chatStore.applyChatEvent(assistantId, event)
      }
    } catch (error) {
      if (!controller.signal.aborted) {
        // 连接中断这类传输层失败不会走 error 事件，仍需兜底
        chatStore.failAssistantMessage(assistantId, describeServerError(error) ?? t('chat.sendFailed'))
      }
    } finally {
      if (activeAbort === controller) activeAbort = null
      chatStore.endAssistantMessage(assistantId)
      chatStore.isSending = false
    }
  }

  return {
    ...storeRefs,
    inputPrompt,
    currentUser,
    currentTheme,
    currentLocale,
    openConversation,
    createConversation,
    renameConversation,
    setPinned,
    deleteConversation,
    sendMessage,
    stopStreaming,
  }
}
