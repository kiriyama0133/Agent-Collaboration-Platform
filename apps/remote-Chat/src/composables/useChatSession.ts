import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { globalStore } from '@agent/app-state'
import {
  clampChatLimits,
  DEFAULT_CHAT_LIMITS,
  hasDesktopBridge,
  type AppSettings,
} from '@agent/platform'
import {
  DEFAULT_AGENT_ID,
  type ChatAttachmentDto,
  type ChatStreamEvent,
} from '@kiriyama-agent/remote-sdk'
import { useI18n } from '@agent/locales'
import { toAgentSteps, useChatStore, type ChatMessage } from '../stores/chatStore'
import { bindMafRuntime, getMafClient } from '../services/mafRuntime'
import { executeChatClientToolIfRegistered, syncChatPluginTools } from '../services/chatTools'
import { describeServerError, notifyError } from '../services/notify'

export interface ChatPluginContribution {
  id: string
  pluginId: string
  label: string
  tooltip?: string
  promptNote: string
}

const MIN_LOADING_MS = 200
let loadToken = 0

async function resolveChatContextBudget(): Promise<number> {
  const settingsBridge = hasDesktopBridge()
    ? (window as { agentBridge?: { settings?: { get(): Promise<AppSettings> } } }).agentBridge
        ?.settings
    : undefined
  if (!settingsBridge) return DEFAULT_CHAT_LIMITS.maxContextTokens

  const current = await settingsBridge.get().catch(() => undefined)
  return current ? clampChatLimits(current.chat).maxContextTokens : DEFAULT_CHAT_LIMITS.maxContextTokens
}

export function useChatSession() {
  bindMafRuntime()
  const chatStore = useChatStore()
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

  function resolveErrorText(event: ChatStreamEvent): string {
    if (event.code) {
      const key = `errorCodes.${event.code}`
      if (te(key)) return t(key)
    }
    return event.message ?? t('chat.sendFailed')
  }

  async function openConversation(conversationId: string) {
    const token = ++loadToken
    chatStore.selectConversation(conversationId)
    chatStore.setMessages([])
    chatStore.isLoadingMessages = true

    const startedAt = performance.now()

    try {
      const history = await getMafClient().getMessages(conversationId)
      if (token !== loadToken) return

      chatStore.setMessages(
        history.map<ChatMessage>((message) => ({
          id: message.id,
          role: message.role === 'assistant' ? 'assistant' : 'user',
          content: message.text,
          attachments: message.attachments?.map((att) => ({
            name: att.name,
            mediaType: att.mediaType,
            dataUrl: att.dataUrl ?? '',
            size: att.size ?? 0,
          })),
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

  async function createConversation(clearHistory = true): Promise<string | null> {
    try {
      const created = await getMafClient().createConversation(t('chat.newConversation'), DEFAULT_AGENT_ID)
      chatStore.upsertConversation({
        id: created.id,
        title: created.title,
        isPinned: created.isPinned,
        lastSequence: created.lastSequence,
        updatedAt: created.updatedAt,
      })
      chatStore.selectConversation(created.id)
      if (clearHistory) chatStore.setMessages([])
      return created.id
    } catch (error) {
      notifyError(t('chat.createFailed'), error)
      return null
    }
  }

  async function deleteConversation(conversationId: string) {
    try {
      await getMafClient().deleteConversation(conversationId)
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

  async function renameConversation(conversationId: string, title: string) {
    const previous = chatStore.conversations.find((item) => item.id === conversationId)?.title
    if (previous === undefined || previous === title) return

    chatStore.patchConversation(conversationId, { title })

    try {
      const saved = await getMafClient().renameConversation(conversationId, title)
      chatStore.patchConversation(conversationId, { title: saved.title })
    } catch (error) {
      chatStore.patchConversation(conversationId, { title: previous })
      notifyError(t('chat.renameFailed'), error)
    }
  }

  async function setPinned(conversationId: string, pinned: boolean) {
    const current = chatStore.conversations.find((item) => item.id === conversationId)
    if (!current || current.isPinned === pinned) return

    const previous = current.isPinned
    chatStore.patchConversation(conversationId, { isPinned: pinned })

    try {
      const saved = await getMafClient().setConversationPinned(conversationId, pinned)
      chatStore.patchConversation(conversationId, { isPinned: saved.isPinned })
    } catch (error) {
      chatStore.patchConversation(conversationId, { isPinned: previous })
      notifyError(t('chat.pinFailed'), error)
    }
  }

  async function sendMessage(payload?: {
    text?: string
    attachments?: ChatAttachmentDto[]
    pluginContributions?: ChatPluginContribution[]
  }) {
    const text = (payload?.text ?? inputPrompt.value).trim()
    const attachments = payload?.attachments ?? []
    const contributions = payload?.pluginContributions ?? []
    if ((!text && attachments.length === 0 && contributions.length === 0) || chatStore.isSending) return

    const promptForModel =
      contributions.length > 0
        ? `${text || '（请基于以下引用的知识库文档回答）'}\n\n[引用扩展上下文]\n${contributions.map((c) => `- ${c.promptNote}`).join('\n')}`
        : text

    inputPrompt.value = ''
    chatStore.appendUserMessage(text || contributions.map((c) => `@${c.label}`).join(' '), attachments)
    const assistantId = chatStore.beginAssistantMessage()
    const controller = new AbortController()
    activeAbort = controller
    chatStore.isSending = true
    chatStore.getTaskReporter()?.reportThinking()
    let endedWithError = false
    const inflightTools = new Set<Promise<void>>()

    try {
      const conversationId = chatStore.activeConversationId ?? (await createConversation(false))
      if (!conversationId) {
        chatStore.removeMessage(assistantId)
        chatStore.getTaskReporter()?.clear()
        return
      }
      if (controller.signal.aborted) {
        chatStore.getTaskReporter()?.clear()
        return
      }

      await syncChatPluginTools()
      if (controller.signal.aborted) {
        chatStore.getTaskReporter()?.clear()
        return
      }

      const maxContextTokens = await resolveChatContextBudget()
      if (controller.signal.aborted) {
        chatStore.getTaskReporter()?.clear()
        return
      }

      for await (const event of getMafClient().streamChat(
        {
          conversationId,
          prompt: promptForModel,
          maxContextTokens: maxContextTokens > 0 ? maxContextTokens : null,
          attachments,
        },
        controller.signal
      )) {
        if (controller.signal.aborted) break
        if (event.event === 'error') {
          endedWithError = true
          const errorMsg = resolveErrorText(event)
          chatStore.failAssistantMessage(assistantId, errorMsg)
          chatStore.getTaskReporter()?.reportFailed(errorMsg)
          return
        }
        if (event.event === 'thought_start') {
          chatStore.getTaskReporter()?.reportThinking()
        } else if (event.event === 'tool_call') {
          chatStore.getTaskReporter()?.reportToolCall(event.toolName ?? 'tool')
          const task = executeChatClientToolIfRegistered(event, controller.signal).finally(() => {
            inflightTools.delete(task)
          })
          inflightTools.add(task)
        } else if (event.event === 'tool_result') {
          chatStore.getTaskReporter()?.reportThinking()
        } else if (event.event === 'message_delta') {
          chatStore.getTaskReporter()?.reportGenerating()
        }
        chatStore.applyChatEvent(assistantId, event)
      }

      if (inflightTools.size > 0) {
        await Promise.allSettled(inflightTools)
      }

      if (controller.signal.aborted) {
        chatStore.getTaskReporter()?.clear()
      } else if (!endedWithError) {
        const finalReply = chatStore.messages.find((item) => item.id === assistantId)?.content
        chatStore.getTaskReporter()?.reportFinished(finalReply)
      }
    } catch (error) {
      if (controller.signal.aborted) {
        chatStore.getTaskReporter()?.clear()
      } else {
        const errorMsg = describeServerError(error) ?? t('chat.sendFailed')
        chatStore.failAssistantMessage(assistantId, errorMsg)
        chatStore.getTaskReporter()?.reportFailed(errorMsg)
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
