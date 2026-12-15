import { onMounted, onUnmounted } from 'vue'
import { DEFAULT_AGENT_ID } from '@kiriyama-agent/remote-sdk'
import { useI18n } from '@agent/locales'
import { useChatStore, type ConversationSummary } from '../stores/chatStore'
import { bindMafRuntime, getMafClient, onMafSettingsChanged } from '../services/mafRuntime'
import { notifyError } from '../services/notify'
import { useChatSession } from './useChatSession'

export function useConversationSync() {
  const client = bindMafRuntime()
  const chatStore = useChatStore()
  const { t } = useI18n()
  const { openConversation } = useChatSession()

  let disposeConversations: (() => void) | null = null
  let disposeSettings: (() => void) | null = null

  async function refreshConversations() {
    if (!client.bridge.isAvailable) return

    try {
      const list = await getMafClient().listConversations({ agentId: DEFAULT_AGENT_ID })
      chatStore.setConversations(
        list.map<ConversationSummary>((item) => ({
          id: item.id,
          title: item.title,
          isPinned: item.isPinned,
          lastSequence: item.lastSequence,
          updatedAt: item.updatedAt,
        }))
      )
    } catch (error) {
      notifyError(t('chat.loadFailed'), error)
    }
  }

  async function reloadConversationsAndActive() {
    await refreshConversations()
    const activeId = chatStore.activeConversationId
    if (activeId && !chatStore.isSending) {
      await openConversation(activeId)
    }
  }

  onMounted(async () => {
    disposeConversations = client.onConversationsChanged(() => void refreshConversations())
    disposeSettings = onMafSettingsChanged(() => void reloadConversationsAndActive())
    await reloadConversationsAndActive()
  })

  onUnmounted(() => {
    disposeConversations?.()
    disposeConversations = null
    disposeSettings?.()
    disposeSettings = null
  })
}
