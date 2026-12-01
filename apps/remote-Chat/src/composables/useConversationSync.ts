import { onMounted, onUnmounted } from 'vue'
import {
  DEFAULT_AGENT_ID,
  HubConnectionTimeoutError,
  fetchConversations,
  onConversationsChanged,
} from '@agent/api-client'
import { useI18n } from '@agent/locales'
import { useChatStore, type ConversationSummary } from '../stores/chatStore'
import { closeConnection, ensureConnection, getConnection } from '../services/chatHub'
import { notifyError } from '../services/notify'
import { useChatSession } from './useChatSession'

/**
 * Chat 微应用挂载即建立 SignalR 连接、拉取会话列表并订阅落库通知，卸载时断开。
 */
export function useConversationSync() {
  const chatStore = useChatStore()
  const { t } = useI18n()
  const { openConversation } = useChatSession()

  let dispose: (() => void) | null = null

  async function refreshConversations() {
    const connection = getConnection()
    if (!connection) return

    try {
      // 只看本 agent 的会话：agent 工作区的会话按项目 id 归属，不该混进聊天列表
      const list = await fetchConversations(connection, { agentId: DEFAULT_AGENT_ID })
      chatStore.setConversations(list.map<ConversationSummary>((item) => ({
        id: item.id,
        title: item.title,
        isPinned: item.isPinned,
        lastSequence: item.lastSequence,
        updatedAt: item.updatedAt,
      })))
    } catch (error) {
      notifyError(t('chat.loadFailed'), error)
    }
  }

  onMounted(async () => {
    try {
      const connection = await ensureConnection()
      // 助手回复落库后服务端会广播，列表的标题与排序都要跟着变
      dispose = onConversationsChanged(connection, () => void refreshConversations())

      await refreshConversations()

      const activeId = chatStore.activeConversationId
      if (activeId) {
        await openConversation(activeId)
      }
    } catch (error) {
      const timedOut = error instanceof HubConnectionTimeoutError
      notifyError(timedOut ? t('chat.connectionTimeoutHint') : t('chat.connectionFailed'), timedOut ? undefined : error)
    }
  })

  onUnmounted(() => {
    dispose?.()
    dispose = null
    void closeConnection()
  })
}
