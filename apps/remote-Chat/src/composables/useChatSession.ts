import { computed, ref } from 'vue'
import { globalStore } from 'host_app/globalStore'
import {
  createConversation as createConversationApi,
  deleteConversation as deleteConversationApi,
  fetchMessages,
  streamChat,
} from '@agent/api-client'
import { useI18n } from '@agent/locales'
import { useChatStore, type ChatMessage } from '../stores/chatStore'
import { ensureConnection, getConnection } from '../services/chatHub'
import { notifyError } from '../services/notify'

/**
 * 聊天会话 Composable
 * 全局状态（登录用户、主题、语言）直接读取宿主暴露的 `host_app/globalStore` 单例；
 * 会话与消息属于本应用内部状态，走 `useChatStore()`。
 */
export function useChatSession() {
  const chatStore = useChatStore()
  const { t } = useI18n()
  const inputPrompt = ref('')

  const currentUser = computed(() => globalStore.user)
  const currentTheme = computed(() => globalStore.theme)
  const currentLocale = computed(() => globalStore.locale)

  async function openConversation(conversationId: string) {
    chatStore.selectConversation(conversationId)

    const connection = getConnection()
    if (!connection) return

    try {
      const history = await fetchMessages(connection, conversationId)
      chatStore.setMessages(
        history.map<ChatMessage>((message) => ({
          id: message.id,
          role: message.role === 'assistant' ? 'assistant' : 'user',
          content: message.text,
          status: 'done',
        }))
      )
    } catch (error) {
      notifyError(t('chat.loadMessagesFailed'), error)
    }
  }

  /** `clearHistory=false` 用于发送消息时按需建会话，避免清掉刚上屏的气泡 */
  async function createConversation(clearHistory = true): Promise<string | null> {
    try {
      const connection = await ensureConnection()
      const conversationId = await createConversationApi(connection, t('chat.newConversation'))
      chatStore.upsertConversation({
        id: conversationId,
        title: t('chat.newConversation'),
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
   * 先上屏再建连：用户气泡与 pending 的助手气泡立刻出现，
   * 后面的失败只影响状态提示，不会出现「点了发送毫无反应」。
   */
  async function sendMessage() {
    const text = inputPrompt.value.trim()
    if (!text || chatStore.isSending) return

    inputPrompt.value = ''
    chatStore.appendUserMessage(text)
    const assistantId = chatStore.beginAssistantMessage()
    chatStore.isSending = true

    try {
      const connection = await ensureConnection()
      const conversationId = chatStore.activeConversationId ?? (await createConversation(false))
      if (!conversationId) {
        chatStore.removeMessage(assistantId)
        return
      }

      for await (const delta of streamChat(connection, conversationId, text)) {
        chatStore.appendAssistantDelta(assistantId, delta)
      }
    } catch (error) {
      chatStore.removeMessage(assistantId)
      notifyError(t('chat.sendFailed'), error)
    } finally {
      chatStore.endAssistantMessage(assistantId)
      chatStore.isSending = false
    }
  }

  return {
    messages: chatStore.messages,
    isSending: computed(() => chatStore.isSending),
    conversations: chatStore.conversations,
    activeConversationId: computed(() => chatStore.activeConversationId),
    activeConversation: computed(() => chatStore.activeConversation),
    inputPrompt,
    currentUser,
    currentTheme,
    currentLocale,
    openConversation,
    createConversation,
    deleteConversation,
    sendMessage,
  }
}
