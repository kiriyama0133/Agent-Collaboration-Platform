import { computed, markRaw, onScopeDispose, ref } from 'vue'
import {
  defineRemoteStore,
  type ChatAttachmentDto,
  type ChatStreamEvent,
  type ChatTraceStepDto,
  type ChatUsage,
  type RemoteTaskReporter,
} from '@kiriyama-agent/remote-sdk'

export type ChatMessageStatus = 'pending' | 'streaming' | 'done' | 'failed'

/** Agent 生命周期，驱动 trace 组件的状态图标与文案 */
export type AgentPhase = 'thinking' | 'generating' | 'tool_running' | 'finished' | 'error'
export type AgentStepKind = 'thought' | 'tool'
export type AgentStepStatus = 'running' | 'completed' | 'failed'

export interface AgentStep {
  id: string
  kind: AgentStepKind
  status: AgentStepStatus
  /** thought 的推理文本，tool 步骤留空 */
  content: string
  toolName?: string
  toolCallId?: string
  args?: unknown
  result?: string
  durationMs?: number
}

export interface ChatMessage {
  id: string
  role: 'user' | 'assistant'
  content: string
  attachments?: ChatAttachmentDto[]
  status: ChatMessageStatus
  phase: AgentPhase
  steps: AgentStep[]
  startedAt: number
  durationMs?: number
  /** 本轮累计用量，按模型请求逐轮累加 */
  usage?: ChatUsage
  /** 发请求前的上下文预算快照，用来解释「为什么历史被裁了」 */
  context?: ChatContextSnapshot
  /** 仅 failed 时有值：可直接展示的友好错误说明 */
  error?: string
}

export interface ChatContextSnapshot {
  estimatedInputTokens: number
  budgetTokens: number
  droppedMessages: number
}

export interface ConversationSummary {
  id: string
  title: string
  isPinned: boolean
  lastSequence: number
  updatedAt: string
}

/** 与后端 ORDER BY 保持一致：置顶优先，再按最后活动时间倒序 */
function compareConversations(left: ConversationSummary, right: ConversationSummary): number {
  if (left.isPinned !== right.isPinned) return left.isPinned ? -1 : 1
  return Date.parse(right.updatedAt) - Date.parse(left.updatedAt)
}

/** 历史消息里的 trace 是完成态，直接映射成步骤，不走状态机 */
export function toAgentSteps(steps?: ChatTraceStepDto[] | null): AgentStep[] {
  return (steps ?? []).map((step) => ({
    id: crypto.randomUUID(),
    kind: step.kind,
    status: step.failed ? 'failed' : 'completed',
    content: step.content ?? '',
    toolName: step.toolName ?? undefined,
    args: step.args,
    result: step.result ?? undefined,
    durationMs: step.durationMs,
  }))
}

export const useChatStore = defineRemoteStore('remote-chat', 'internal', () => {
  const messages = ref<ChatMessage[]>([])
  const isSending = ref(false)
  /** 切换会话拉取历史期间为 true，内容区用骨架屏占位 */
  const isLoadingMessages = ref(false)
  const conversations = ref<ConversationSummary[]>([])
  const activeConversationId = ref<string | null>(null)
  let taskReporter: RemoteTaskReporter | null = null
  const activeBlobUrls: string[] = []

  function toLightweightBlobUrl(dataUrl: string, mediaType: string): string {
    if (!dataUrl.startsWith('data:')) return dataUrl
    const comma = dataUrl.indexOf(',')
    if (comma < 0) return dataUrl
    try {
      const binary = atob(dataUrl.slice(comma + 1))
      const bytes = new Uint8Array(binary.length)
      for (let i = 0; i < binary.length; i += 1) {
        bytes[i] = binary.charCodeAt(i)
      }
      const url = URL.createObjectURL(new Blob([bytes], { type: mediaType || 'image/png' }))
      activeBlobUrls.push(url)
      while (activeBlobUrls.length > 16) {
        const evicted = activeBlobUrls.shift()
        if (evicted) URL.revokeObjectURL(evicted)
      }
      return url
    } catch {
      return dataUrl
    }
  }

  function clearBlobUrls() {
    while (activeBlobUrls.length > 0) {
      const url = activeBlobUrls.pop()
      if (url) URL.revokeObjectURL(url)
    }
  }

  function bindTaskReporter(reporter: RemoteTaskReporter | null) {
    if (taskReporter && taskReporter !== reporter) {
      taskReporter.dispose()
    }
    taskReporter = reporter
  }

  function getTaskReporter(): RemoteTaskReporter | null {
    return taskReporter
  }

  onScopeDispose(() => {
    clearBlobUrls()
    taskReporter?.dispose()
  })

  const activeConversation = computed(
    () => conversations.value.find((item) => item.id === activeConversationId.value) ?? null
  )

  function selectConversation(conversationId: string | null) {
    activeConversationId.value = conversationId
  }

  /** 会话列表来自 SignalR；当前选中项不在列表内时回退到最新的一条 */
  function setConversations(list: ConversationSummary[]) {
    conversations.value = list.toSorted(compareConversations)
    if (!conversations.value.some((item) => item.id === activeConversationId.value)) {
      activeConversationId.value = conversations.value[0]?.id ?? null
    }
  }

  function upsertConversation(conversation: ConversationSummary) {
    const index = conversations.value.findIndex((item) => item.id === conversation.id)
    if (index >= 0) {
      conversations.value[index] = conversation
    } else {
      conversations.value.push(conversation)
    }

    conversations.value = conversations.value.toSorted(compareConversations)
  }

  /** 后端不回列表，重命名与置顶都在本地改完再按同一套规则重排 */
  function patchConversation(conversationId: string, patch: Partial<ConversationSummary>) {
    const item = conversations.value.find((entry) => entry.id === conversationId)
    if (!item) return
    Object.assign(item, patch)
    conversations.value = conversations.value.toSorted(compareConversations)
  }

  function removeConversation(conversationId: string) {
    conversations.value = conversations.value.filter((item) => item.id !== conversationId)
    if (activeConversationId.value === conversationId) {
      activeConversationId.value = conversations.value[0]?.id ?? null
    }
  }

  function setMessages(list: ChatMessage[]) {
    clearBlobUrls()
    messages.value = list
  }

  function appendUserMessage(content: string, attachments?: ChatAttachmentDto[]): string {
    const uiAttachments =
      attachments && attachments.length > 0
        ? markRaw(
            attachments.map((att) => ({
              ...att,
              dataUrl: toLightweightBlobUrl(att.dataUrl, att.mediaType),
            }))
          )
        : undefined
    const message: ChatMessage = {
      id: crypto.randomUUID(),
      role: 'user',
      content,
      attachments: uiAttachments,
      status: 'done',
      phase: 'finished',
      steps: [],
      startedAt: Date.now(),
    }
    messages.value.push(message)
    return message.id
  }

  /** 先插入一条 pending 气泡，首个事件到达前先显示「思考中」 */
  function beginAssistantMessage(): string {
    const message: ChatMessage = {
      id: crypto.randomUUID(),
      role: 'assistant',
      content: '',
      status: 'pending',
      phase: 'thinking',
      steps: [],
      startedAt: Date.now(),
    }
    messages.value.push(message)
    return message.id
  }

  function findMessage(messageId: string) {
    return messages.value.find((item) => item.id === messageId)
  }

  function closeRunningSteps(message: ChatMessage, kind?: AgentStepKind) {
    for (const step of message.steps) {
      if (step.status !== 'running') continue
      if (kind && step.kind !== kind) continue
      step.status = 'completed'
    }
  }

  function lastStepOf(message: ChatMessage, kind: AgentStepKind) {
    for (let index = message.steps.length - 1; index >= 0; index -= 1) {
      if (message.steps[index].kind === kind) return message.steps[index]
    }
    return undefined
  }

  /**
   * 事件流 → 状态机。phase 的迁移只在这里发生，组件只读不判断，
   * 实时流与历史回放共用同一份字段。
   */
  function applyChatEvent(messageId: string, event: ChatStreamEvent) {
    const message = findMessage(messageId)
    if (!message) return

    switch (event.event) {
      case 'turn_started':
        message.phase = 'thinking'
        if (event.estimatedInputTokens !== undefined && event.budgetTokens !== undefined) {
          message.context = {
            estimatedInputTokens: event.estimatedInputTokens,
            budgetTokens: event.budgetTokens,
            droppedMessages: event.droppedMessages ?? 0,
          }
        }
        break

      case 'thought_start':
        closeRunningSteps(message)
        message.steps.push({
          id: crypto.randomUUID(),
          kind: 'thought',
          status: 'running',
          content: event.content ?? '',
        })
        message.phase = 'thinking'
        break

      case 'thought_delta': {
        const thought = lastStepOf(message, 'thought')
        if (thought) thought.content += event.content ?? ''
        break
      }

      case 'message_delta':
        closeRunningSteps(message, 'thought')
        message.content += event.content ?? ''
        message.status = 'streaming'
        message.phase = 'generating'
        break

      case 'usage': {
        // 一轮对话可能调 1~4 次模型，每轮推一次，这里累加成整轮
        const usage = message.usage ?? {
          inputTokens: 0,
          outputTokens: 0,
          cachedInputTokens: 0,
          reasoningTokens: 0,
        }

        usage.inputTokens += event.inputTokens ?? 0
        usage.outputTokens += event.outputTokens ?? 0
        usage.cachedInputTokens += event.cachedInputTokens ?? 0
        usage.reasoningTokens += event.reasoningTokens ?? 0
        message.usage = usage
        break
      }

      case 'tool_call':
        closeRunningSteps(message)
        message.steps.push({
          id: crypto.randomUUID(),
          kind: 'tool',
          status: 'running',
          content: '',
          toolName: event.toolName,
          toolCallId: event.toolCallId,
          args: event.args,
        })
        message.phase = 'tool_running'
        break

      case 'tool_result': {
        const step =
          message.steps.find(
            (item) => item.kind === 'tool' && !!event.toolCallId && item.toolCallId === event.toolCallId
          ) ?? lastStepOf(message, 'tool')

        if (step) {
          step.status = event.failed ? 'failed' : 'completed'
          step.result = event.result
          step.durationMs = event.durationMs
        }

        // 结果喂回模型，接下来又是一轮思考
        message.phase = message.content ? 'generating' : 'thinking'
        break
      }

      case 'turn_finished':
        closeRunningSteps(message)
        message.phase = 'finished'
        message.durationMs = event.durationMs
        break

      case 'error':
        closeRunningSteps(message)
        message.phase = 'error'
        break
    }
  }

  function endAssistantMessage(messageId: string) {
    const message = findMessage(messageId)
    // 已标记失败的气泡保持失败态，别被收尾覆盖成 done
    if (!message || message.status === 'failed') return
    closeRunningSteps(message)
    message.status = 'done'
    message.phase = 'finished'
  }

  /** 失败也保留气泡，把原因贴在原地 —— toast 会自动消失，原地提示才能回看 */
  function failAssistantMessage(messageId: string, error: string) {
    const message = findMessage(messageId)
    if (!message) return
    closeRunningSteps(message)
    message.status = 'failed'
    message.phase = 'error'
    message.error = error
  }

  function removeMessage(messageId: string) {
    messages.value = messages.value.filter((item) => item.id !== messageId)
  }

  return {
    messages,
    isSending,
    isLoadingMessages,
    conversations,
    activeConversationId,
    activeConversation,
    selectConversation,
    setConversations,
    upsertConversation,
    patchConversation,
    removeConversation,
    setMessages,
    appendUserMessage,
    beginAssistantMessage,
    applyChatEvent,
    endAssistantMessage,
    failAssistantMessage,
    removeMessage,
    bindTaskReporter,
    getTaskReporter,
  }
})
