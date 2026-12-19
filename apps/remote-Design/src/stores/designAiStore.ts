import { markRaw, onScopeDispose, ref, watch } from 'vue'
import {
  defineRemoteStore,
  type ChatTraceStepDto,
  type ConversationDto,
  type ConversationMessageDto,
  type RemoteTaskReporter,
} from '@kiriyama-agent/remote-sdk'
import type {
  DesignAgentMode as MafAgentMode,
  DesignPlanDecisionDto as MafPlanDecisionDto,
  DesignPlanProposalDto as MafPlanProposalDto,
} from '../contracts/maf'
import type { AgentPhase, AgentStep } from '@agent/design-system'
import {
  describeDesignAgentError,
  listDesignConversations,
  loadDesignConversationMessages,
  runDesignAgentTurn,
  setDesignStyleSession,
  submitDesignPlanDecision,
} from '../services/designAgentSession'
import { parseStoredUserMessage, type MentionedLayerRef } from '../services/designMentions'
import { bindMafRuntime, onMafRuntimeBound, onMafSettingsChanged } from '../services/mafRuntime'
import { useDesignStore } from './designStore'

export interface DesignMessage {
  id: string
  role: 'user' | 'assistant'
  content: string
  mentions: MentionedLayerRef[]
  status: 'streaming' | 'done' | 'failed'
  phase: AgentPhase
  steps: AgentStep[]
  startedAt: number
  durationMs?: number
  error?: string
  plan?: MafPlanProposalDto
  planDecision?: MafPlanDecisionDto
  submittingPlan?: boolean
}

const MAX_UI_STEP_RESULT_CHARS = 12_000
const MAX_LIVE_PREVIEW_BLOBS = 12

function truncateUiResult(raw: string | undefined | null): string | undefined {
  if (raw == null) return undefined
  if (raw.length <= MAX_UI_STEP_RESULT_CHARS) return raw
  return `${raw.slice(0, MAX_UI_STEP_RESULT_CHARS)}\n… [UI 轨迹已折叠其余 ${raw.length - MAX_UI_STEP_RESULT_CHARS} 字符]`
}

function freezeRawObject<T>(val: T): T {
  return val && typeof val === 'object' ? markRaw(val) : val
}

function toDesignSteps(steps?: ChatTraceStepDto[] | null): AgentStep[] {
  return (steps ?? []).map((step) => ({
    id: crypto.randomUUID(),
    kind: step.kind,
    status: step.failed ? 'failed' : 'completed',
    content: step.content ?? '',
    toolName: step.toolName ?? undefined,
    args: freezeRawObject(step.args),
    result: truncateUiResult(step.result),
    durationMs: step.durationMs,
  }))
}

function toDesignMessage(dto: ConversationMessageDto): DesignMessage {
  const isAssistant = dto.role === 'assistant'
  const parsed = isAssistant
    ? { content: dto.text, mentions: [] }
    : parseStoredUserMessage(dto.text)
  return {
    id: dto.id,
    role: isAssistant ? 'assistant' : 'user',
    content: parsed.content,
    mentions: markRaw(parsed.mentions),
    status: 'done',
    phase: 'finished',
    steps: toDesignSteps(dto.steps),
    startedAt: Date.parse(dto.createdAt) || Date.now(),
  }
}

export const useDesignAiStore = defineRemoteStore('remote-design', 'ai-chat', () => {
  bindMafRuntime()
  const designStore = useDesignStore()

  const messages = ref<DesignMessage[]>([])
  const conversations = ref<ConversationDto[]>([])
  const conversationId = ref<string | null>(null)
  const loadingHistory = ref(false)
  const draft = ref('')
  const mentionedLayers = ref<MentionedLayerRef[]>([])
  const agentMode = ref<MafAgentMode>('agent')
  const isRunning = ref(false)

  let hydratedCanvasId: string | null = null
  let activeAbort: AbortController | null = null
  let loadToken = 0
  let taskReporter: RemoteTaskReporter | null = null
  const activePreviewBlobUrls: string[] = []

  function bindTaskReporter(reporter: RemoteTaskReporter | null) {
    if (taskReporter && taskReporter !== reporter) {
      taskReporter.dispose()
    }
    taskReporter = reporter
  }

  function toLightweightPreviewImages<
    T extends { name: string; mediaType: string; dataUrl: string; size: number },
  >(images?: T[]): T[] | undefined {
    if (!images || images.length === 0) return undefined
    return markRaw(
      images.map((img) => {
        if (!img.dataUrl.startsWith('data:')) return img
        const comma = img.dataUrl.indexOf(',')
        if (comma < 0) return img
        try {
          const binary = atob(img.dataUrl.slice(comma + 1))
          const bytes = new Uint8Array(binary.length)
          for (let i = 0; i < binary.length; i += 1) {
            bytes[i] = binary.charCodeAt(i)
          }
          const url = URL.createObjectURL(new Blob([bytes], { type: img.mediaType || 'image/png' }))
          activePreviewBlobUrls.push(url)
          while (activePreviewBlobUrls.length > MAX_LIVE_PREVIEW_BLOBS) {
            const evicted = activePreviewBlobUrls.shift()
            if (evicted) URL.revokeObjectURL(evicted)
          }
          return { ...img, dataUrl: url }
        } catch {
          return img
        }
      })
    )
  }

  function clearPreviewResources() {
    while (activePreviewBlobUrls.length > 0) {
      const url = activePreviewBlobUrls.pop()
      if (url) URL.revokeObjectURL(url)
    }
  }

  function stopTurn() {
    activeAbort?.abort()
  }

  async function refreshCanvasConversations(canvasId: string): Promise<ConversationDto[]> {
    try {
      const list = await listDesignConversations(canvasId)
      if (designStore.activeCanvasId === canvasId) {
        conversations.value = list
      }
      return list
    } catch {
      return []
    }
  }

  async function openHistoryConversation(id: string) {
    if (isRunning.value || id === conversationId.value) return
    const token = ++loadToken
    loadingHistory.value = true
    try {
      const history = await loadDesignConversationMessages(id)
      if (token !== loadToken) return
      clearPreviewResources()
      conversationId.value = id
      setDesignStyleSession(id)
      messages.value = history.map(toDesignMessage)
    } finally {
      if (token === loadToken) loadingHistory.value = false
    }
  }

  async function restoreCanvasHistory(canvasId: string) {
    hydratedCanvasId = canvasId
    const token = ++loadToken
    loadingHistory.value = true
    clearPreviewResources()
    messages.value = []
    mentionedLayers.value = []
    conversationId.value = null
    conversations.value = []

    try {
      const list = await listDesignConversations(canvasId)
      if (token !== loadToken) return
      conversations.value = list

      const latest = list[0]
      if (!latest) return

      const history = await loadDesignConversationMessages(latest.id)
      if (token !== loadToken) return
      conversationId.value = latest.id
      setDesignStyleSession(latest.id)
      messages.value = history.map(toDesignMessage)
    } catch {
      // 后端未就绪时不阻塞画布编辑
    } finally {
      if (token === loadToken) loadingHistory.value = false
    }
  }

  function ensureCanvasHistoryLoaded() {
    const currentId = designStore.activeCanvasId
    if (!currentId || isRunning.value) return
    if (hydratedCanvasId !== currentId) {
      void restoreCanvasHistory(currentId)
    }
  }

  function startNewChat() {
    if (isRunning.value) return
    setDesignStyleSession(`new-${Date.now()}`)
    clearPreviewResources()
    messages.value = []
    mentionedLayers.value = []
    conversationId.value = null
  }

  function onHistorySelect(value: string) {
    if (value === 'new') startNewChat()
    else if (value !== 'empty') void openHistoryConversation(value)
  }

  watch(
    () => designStore.activeCanvasId,
    (nextCanvasId) => {
      if (!nextCanvasId || isRunning.value) return
      if (hydratedCanvasId !== nextCanvasId) {
        void restoreCanvasHistory(nextCanvasId)
      }
    }
  )

  const offRuntimeBound = onMafRuntimeBound(() => {
    if (designStore.activeCanvasId && !isRunning.value && conversations.value.length === 0) {
      void restoreCanvasHistory(designStore.activeCanvasId)
    }
  })

  const offSettingsChanged = onMafSettingsChanged(() => {
    if (designStore.activeCanvasId && !isRunning.value) {
      void restoreCanvasHistory(designStore.activeCanvasId)
    }
  })

  onScopeDispose(() => {
    activeAbort?.abort()
    offRuntimeBound()
    offSettingsChanged()
    clearPreviewResources()
    taskReporter?.dispose()
  })

  async function submit(promptText?: string, explicitMentions?: MentionedLayerRef[]) {
    const rawText = (promptText ?? draft.value).trim()
    const turnMentions = explicitMentions ? [...explicitMentions] : [...mentionedLayers.value]
    if ((!rawText && turnMentions.length === 0) || isRunning.value) return

    const canvas = designStore.activeCanvas
    if (!canvas) return

    const effectivePrompt =
      rawText ||
      `请检查并优化所引用的图层：${turnMentions.map((item) => `@${item.name}`).join('、')}`

    if (promptText === undefined) {
      draft.value = ''
    }
    mentionedLayers.value = []

    const now = Date.now()
    messages.value.push({
      id: crypto.randomUUID(),
      role: 'user',
      content: rawText,
      mentions: markRaw(turnMentions),
      status: 'done',
      phase: 'finished',
      steps: [],
      startedAt: now,
    })

    const assistant: DesignMessage = {
      id: crypto.randomUUID(),
      role: 'assistant',
      content: '',
      mentions: [],
      status: 'streaming',
      phase: 'thinking',
      steps: [],
      startedAt: now,
    }
    messages.value.push(assistant)
    const reactiveAssistant = messages.value[messages.value.length - 1]
    const controller = new AbortController()
    activeAbort = controller
    isRunning.value = true
    taskReporter?.reportThinking(`正在处理画布「${canvas.name}」`)

    try {
      const nextConversationId = await runDesignAgentTurn(
        canvas.id,
        canvas.name,
        conversationId.value,
        effectivePrompt,
        {
          thoughtStart(thought) {
            reactiveAssistant.phase = 'thinking'
            reactiveAssistant.steps.push({
              id: crypto.randomUUID(),
              kind: 'thought',
              content: thought,
              status: 'running',
            })
            taskReporter?.reportThinking(`正在思考画布「${canvas.name}」`)
          },
          thoughtDelta(chunk) {
            const last = reactiveAssistant.steps.at(-1)
            if (last && last.kind === 'thought') {
              last.content = `${last.content}${chunk}`
            }
          },
          toolStart(callId, name, args) {
            reactiveAssistant.phase = 'tool_running'
            reactiveAssistant.steps.push({
              id: callId || crypto.randomUUID(),
              kind: 'tool',
              content: '',
              toolName: name,
              args: freezeRawObject(args),
              status: 'running',
            })
            taskReporter?.reportToolCall(name)
          },
          toolResult(callId, result, failed, images) {
            const step = reactiveAssistant.steps.find((item) => item.id === callId)
            if (step) {
              step.result = truncateUiResult(result)
              step.status = failed ? 'failed' : 'completed'
              const previewImages = toLightweightPreviewImages(images)
              if (previewImages?.length) step.images = previewImages
            }
            const runningTool = reactiveAssistant.steps.find(
              (item) => item.kind === 'tool' && item.status === 'running'
            )
            if (runningTool?.toolName) {
              reactiveAssistant.phase = 'tool_running'
              taskReporter?.reportToolCall(runningTool.toolName)
            } else {
              reactiveAssistant.phase = 'thinking'
              taskReporter?.reportThinking()
            }
          },
          planRequested(plan) {
            reactiveAssistant.plan = markRaw(plan)
            reactiveAssistant.planDecision = undefined
            reactiveAssistant.submittingPlan = false
            taskReporter?.reportPlanWaiting(plan.title)
          },
          planResolved(decision) {
            reactiveAssistant.planDecision = markRaw(decision)
            reactiveAssistant.submittingPlan = false
            if (decision.approved) {
              taskReporter?.reportThinking()
            }
          },
          delta(chunk) {
            reactiveAssistant.phase = 'generating'
            reactiveAssistant.content += chunk
            taskReporter?.reportGenerating()
          },
        },
        controller.signal,
        turnMentions,
        agentMode.value
      )

      if (nextConversationId) conversationId.value = nextConversationId
      reactiveAssistant.status = 'done'
      reactiveAssistant.phase = 'finished'
      taskReporter?.reportFinished(reactiveAssistant.content || `画布「${canvas.name}」绘制已完成`)
    } catch (error) {
      if (controller.signal.aborted) {
        reactiveAssistant.status = 'done'
        reactiveAssistant.phase = 'finished'
        taskReporter?.clear()
      } else {
        reactiveAssistant.status = 'failed'
        reactiveAssistant.phase = 'error'
        reactiveAssistant.error = describeDesignAgentError(error)
        taskReporter?.reportFailed(reactiveAssistant.error)
      }
    } finally {
      if (activeAbort === controller) activeAbort = null
      for (const step of reactiveAssistant.steps) {
        if (step.status === 'running') step.status = 'completed'
      }
      reactiveAssistant.durationMs = Date.now() - reactiveAssistant.startedAt
      isRunning.value = false
      void refreshCanvasConversations(canvas.id)
    }
  }

  async function decidePlan(messageId: string, decision: MafPlanDecisionDto) {
    const target = messages.value.find((item) => item.id === messageId)
    if (!target?.plan || target.submittingPlan) return
    target.submittingPlan = true
    try {
      const accepted = await submitDesignPlanDecision({
        requestId: target.plan.requestId,
        approved: decision.approved,
        selectedOptionId: decision.selectedOptionId ?? null,
        selectedOptionLabel: decision.selectedOptionLabel ?? null,
        customInput: decision.customInput ?? null,
      })
      if (accepted) {
        target.planDecision = decision
        if (decision.approved) {
          taskReporter?.reportThinking()
        } else {
          taskReporter?.clear()
        }
      }
    } finally {
      target.submittingPlan = false
    }
  }

  return {
    messages,
    conversations,
    conversationId,
    loadingHistory,
    draft,
    mentionedLayers,
    agentMode,
    isRunning,
    bindTaskReporter,
    ensureCanvasHistoryLoaded,
    restoreCanvasHistory,
    openHistoryConversation,
    startNewChat,
    onHistorySelect,
    submit,
    decidePlan,
    stopTurn,
  }
})
