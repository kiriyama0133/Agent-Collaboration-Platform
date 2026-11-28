import { computed, ref } from 'vue'
import { defineStore } from 'pinia'

export type ChatMessageStatus = 'pending' | 'streaming' | 'done'

export interface ChatMessage {
  id: string
  role: 'user' | 'assistant'
  content: string
  status: ChatMessageStatus
}

export interface ConversationSummary {
  id: string
  title: string
  lastSequence: number
  updatedAt: string
}

export const useChatStore = defineStore('remote-chat-internal', () => {
  const messages = ref<ChatMessage[]>([])
  const isSending = ref(false)
  const conversations = ref<ConversationSummary[]>([])
  const activeConversationId = ref<string | null>(null)

  const activeConversation = computed(
    () => conversations.value.find((item) => item.id === activeConversationId.value) ?? null
  )

  function selectConversation(conversationId: string | null) {
    activeConversationId.value = conversationId
  }

  /** 会话列表来自 SignalR；当前选中项不在列表内时回退到最新的一条 */
  function setConversations(list: ConversationSummary[]) {
    conversations.value = list
    if (!list.some((item) => item.id === activeConversationId.value)) {
      activeConversationId.value = list[0]?.id ?? null
    }
  }

  function upsertConversation(conversation: ConversationSummary) {
    const index = conversations.value.findIndex((item) => item.id === conversation.id)
    if (index >= 0) {
      conversations.value[index] = conversation
      return
    }

    conversations.value.unshift(conversation)
  }

  function removeConversation(conversationId: string) {
    conversations.value = conversations.value.filter((item) => item.id !== conversationId)
    if (activeConversationId.value === conversationId) {
      activeConversationId.value = conversations.value[0]?.id ?? null
    }
  }

  function setMessages(list: ChatMessage[]) {
    messages.value = list
  }

  function appendUserMessage(content: string): string {
    const message: ChatMessage = {
      id: crypto.randomUUID(),
      role: 'user',
      content,
      status: 'done',
    }
    messages.value.push(message)
    return message.id
  }

  /** 先插入一条 pending 气泡，首字到达前显示「思考中」 */
  function beginAssistantMessage(): string {
    const message: ChatMessage = {
      id: crypto.randomUUID(),
      role: 'assistant',
      content: '',
      status: 'pending',
    }
    messages.value.push(message)
    return message.id
  }

  function appendAssistantDelta(messageId: string, delta: string) {
    const message = messages.value.find((item) => item.id === messageId)
    if (!message) return
    message.content += delta
    message.status = 'streaming'
  }

  function endAssistantMessage(messageId: string) {
    const message = messages.value.find((item) => item.id === messageId)
    if (message) message.status = 'done'
  }

  function removeMessage(messageId: string) {
    messages.value = messages.value.filter((item) => item.id !== messageId)
  }

  return {
    messages,
    isSending,
    conversations,
    activeConversationId,
    activeConversation,
    selectConversation,
    setConversations,
    upsertConversation,
    removeConversation,
    setMessages,
    appendUserMessage,
    beginAssistantMessage,
    appendAssistantDelta,
    endAssistantMessage,
    removeMessage,
  }
})
