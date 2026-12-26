import { markRaw, onScopeDispose, ref } from 'vue'
import {
  defineRemoteStore,
  type ChatAttachmentDto,
  type ConversationDto,
  type ConversationMessageDto,
  type ChatTraceStepDto,
  type RemoteTaskReporter,
} from '@kiriyama-agent/remote-sdk'
import type {
  MafAgentMode,
  MafInterviewSetupDecisionDto,
  MafInterviewSetupDecisionInput,
  MafInterviewSetupProposalDto,
  MafInterviewStateDto,
  MafPlanDecisionDto,
  MafPlanProposalDto,
  MafStudyPlanDecisionDto,
  MafStudyPlanDecisionInput,
  MafStudyPlanProposalDto,
  MafStudyStateDto,
} from '../contracts/maf'
import type { PluginPromptContribution } from '../contracts/slots'
import type { AgentFileChange, AgentImage } from '@agent/tools'
import {
  loadAgentInterviewState,
  loadAgentStudyState,
  streamAgentTurn,
  submitAgentInterviewSetup,
  submitAgentPlanDecision,
  submitAgentStudyDecision,
  type AgentPrompt,
  type AgentTurnContext,
  type AgentTurnHandlers,
} from '../services/agentTurn'
import { COMMAND_TOOL_NAME } from '../services/shellTools'
import { onMafSettingsChanged } from '../services/mafRuntime'
import * as session from '../services/agentSession'

export type AgentPhase = 'thinking' | 'generating' | 'tool_running' | 'finished' | 'error'
export type AgentStepKind = 'thought' | 'tool'
export type AgentStepStatus = 'running' | 'completed' | 'failed'
export type AgentMessageStatus = 'streaming' | 'done' | 'failed'

export interface AgentStep {
  id: string
  kind: AgentStepKind
  status: AgentStepStatus
  /** thought 的推理文本，tool 步骤留空 */
  content: string
  toolName?: string
  /** 模型给的调用 id：同轮多个工具时靠它把结果对回正确的步骤 */
  callId?: string
  args?: unknown
  result?: string
  /** 写工具留下的前后快照；只给 UI 渲染 diff，不回填后端 */
  change?: AgentFileChange
  /** 截图工具产出的图片，只给 UI 预览 */
  images?: AgentImage[]
  durationMs?: number
}

export interface AgentMessage {
  id: string
  role: 'user' | 'assistant'
  content: string
  status: AgentMessageStatus
  phase: AgentPhase
  steps: AgentStep[]
  startedAt: number
  durationMs?: number
  error?: string
  /** 用户消息里 @ 引用的文件路径，只用于回看时展示 */
  references?: string[]
  /** 用户消息通过插件扩展插槽引用的上下文条目 */
  pluginContributions?: Array<Pick<PluginPromptContribution, 'id' | 'label' | 'tooltip'>>
  /** 用户消息带的图片 */
  attachments?: ChatAttachmentDto[]
  /** Plan 模式规划提案与 Human-in-the-Loop 确认状态 */
  plan?: MafPlanProposalDto
  planDecision?: MafPlanDecisionDto
  submittingPlan?: boolean
  /** Study 模式路线规划提案与确认状态 */
  studyPlan?: MafStudyPlanProposalDto
  studyPlanDecision?: MafStudyPlanDecisionDto
  submittingStudyPlan?: boolean
  /** Interview 模式开场配置提案与确认状态 */
  interviewSetup?: MafInterviewSetupProposalDto
  interviewSetupDecision?: MafInterviewSetupDecisionDto
  submittingInterviewSetup?: boolean
}

const MAX_UI_STEP_RESULT_CHARS = 12_000
const MAX_UI_DIFF_FILE_CHARS = 48_000
const MAX_LIVE_PREVIEW_BLOBS = 16

function truncateUiText(raw: string | undefined | null, limit: number): string | undefined {
  if (raw == null) return undefined
  if (raw.length <= limit) return raw
  return `${raw.slice(0, limit)}\n… [UI 预览已折叠其余 ${raw.length - limit} 字符]`
}

function freezeRawObject<T>(val: T): T {
  return val && typeof val === 'object' ? markRaw(val) : val
}

function compactChangeSnapshot(change?: AgentFileChange): AgentFileChange | undefined {
  if (!change) return undefined
  const before =
    change.before.length > MAX_UI_DIFF_FILE_CHARS
      ? `${change.before.slice(0, MAX_UI_DIFF_FILE_CHARS)}\n/* … truncated … */`
      : change.before
  const after =
    change.after.length > MAX_UI_DIFF_FILE_CHARS
      ? `${change.after.slice(0, MAX_UI_DIFF_FILE_CHARS)}\n/* … truncated … */`
      : change.after
  return markRaw({
    ...change,
    before,
    after,
  })
}

/** 历史里的步骤已经结束，不存在「进行中」；失败态照实保留，便于回看当时哪步炸了 */
function toSteps(steps?: ChatTraceStepDto[] | null): AgentStep[] {
  return (steps ?? []).map((step) => ({
    id: crypto.randomUUID(),
    kind: step.kind,
    status: step.failed ? 'failed' : 'completed',
    content: step.content ?? '',
    toolName: step.toolName ?? undefined,
    args: freezeRawObject(step.args),
    result: truncateUiText(step.result, MAX_UI_STEP_RESULT_CHARS),
    durationMs: step.durationMs,
  }))
}

function toMessage(message: ConversationMessageDto): AgentMessage {
  return {
    id: message.id,
    role: message.role === 'assistant' ? 'assistant' : 'user',
    content: message.text,
    status: 'done',
    phase: 'finished',
    steps: toSteps(message.steps),
    startedAt: Date.parse(message.createdAt) || Date.now(),
    // 历史消息只落元信息（字节不进库），所以这里的 dataUrl 是空串，UI 显示占位
    attachments: message.attachments
      ? markRaw(message.attachments.map((item) => ({ ...item, dataUrl: item.dataUrl ?? '' })))
      : undefined,
  }
}

export const useAgentChatStore = defineRemoteStore('remote-agent', 'chat', () => {
  const messages = ref<AgentMessage[]>([])
  const isRunning = ref(false)
  const mode = ref<MafAgentMode>('agent')
  const studyState = ref<MafStudyStateDto | null>(null)
  const interviewState = ref<MafInterviewStateDto | null>(null)
  let currentAbort: AbortController | null = null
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
      while (activeBlobUrls.length > MAX_LIVE_PREVIEW_BLOBS) {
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

  onScopeDispose(() => {
    currentAbort?.abort()
    clearBlobUrls()
    taskReporter?.dispose()
  })

  function stop() {
    currentAbort?.abort()
  }

  /** 当前项目的会话列表，后端已按置顶/更新时间排好 */
  const conversations = ref<ConversationDto[]>([])
  const activeId = ref<string>()
  const loadingHistory = ref(false)
  const historyError = ref<string>()

  function closeRunningSteps(message: AgentMessage, kind?: AgentStepKind) {
    for (const step of message.steps) {
      if (step.status === 'running' && (!kind || step.kind === kind)) step.status = 'completed'
    }
  }

  function lastRunningStep(message: AgentMessage, kind: AgentStepKind) {
    for (let index = message.steps.length - 1; index >= 0; index -= 1) {
      const step = message.steps[index]
      if (step.kind === kind && step.status === 'running') return step
    }
    return undefined
  }

  async function refreshConversations(): Promise<ConversationDto[]> {
    const list = await session.listConversations()
    conversations.value = list
    return list
  }

  /**
   * 换项目：会话列表、当前会话、消息全部作废。
   * 只清对话不动列表的是 startNew——两个动作语义不同，不能合成一个。
   */
  function reset() {
    currentAbort?.abort()
    currentAbort = null
    clearBlobUrls()
    taskReporter?.clear()
    messages.value = []
    isRunning.value = false
    conversations.value = []
    activeId.value = undefined
    studyState.value = null
    interviewState.value = null
    historyError.value = undefined
    session.resetConversation()
  }

  /** 新对话：列表留着，只是不再指向任何一条已落库的会话 */
  function startNew() {
    clearBlobUrls()
    messages.value = []
    activeId.value = undefined
    studyState.value = null
    interviewState.value = null
    historyError.value = undefined
    session.resetConversation()
  }

  /** 打开历史会话；本轮正在跑时不允许切，否则流会写进另一条会话 */
  async function open(id: string) {
    if (isRunning.value || id === activeId.value) return

    loadingHistory.value = true
    historyError.value = undefined

    try {
      const [history, persistedStudy, persistedInterview] = await Promise.all([
        session.openConversation(id),
        loadAgentStudyState(id),
        loadAgentInterviewState(id),
      ])
      clearBlobUrls()
      activeId.value = id
      messages.value = history.map(toMessage)
      studyState.value = persistedStudy ? markRaw(persistedStudy) : null
      interviewState.value = persistedInterview ? markRaw(persistedInterview) : null
      if (persistedInterview && persistedInterview.phase === 'interviewing') {
        mode.value = 'interview'
      } else if (persistedStudy && persistedStudy.phase === 'learning') {
        mode.value = 'study'
      }
    } catch (error) {
      historyError.value = error instanceof Error ? error.message : String(error)
    } finally {
      loadingHistory.value = false
    }
  }

  /** 进入项目时恢复最近一条会话；force=true 用于模型配置保存后重新拉取当前会话 */
  async function restore(force = false) {
    if (isRunning.value || (!force && messages.value.length > 0)) return

    loadingHistory.value = true
    historyError.value = undefined

    try {
      const list = await refreshConversations()
      const targetId =
        activeId.value && list.some((item) => item.id === activeId.value)
          ? activeId.value
          : list[0]?.id
      if (!targetId) {
        activeId.value = undefined
        messages.value = []
        studyState.value = null
        interviewState.value = null
        return
      }

      const [history, persistedStudy, persistedInterview] = await Promise.all([
        session.openConversation(targetId),
        loadAgentStudyState(targetId),
        loadAgentInterviewState(targetId),
      ])
      clearBlobUrls()
      activeId.value = targetId
      messages.value = history.map(toMessage)
      studyState.value = persistedStudy ? markRaw(persistedStudy) : null
      interviewState.value = persistedInterview ? markRaw(persistedInterview) : null
    } catch (error) {
      historyError.value = error instanceof Error ? error.message : String(error)
    } finally {
      loadingHistory.value = false
    }
  }

  onMafSettingsChanged(() => {
    void restore(true)
  })

  async function send(
    prompt: AgentPrompt,
    context: Omit<AgentTurnContext, 'prompt' | 'conversationId' | 'references'>,
    onFileChange?: (change: AgentFileChange) => void,
    onWorkspaceChange?: () => void
  ) {
    if (isRunning.value) return
    isRunning.value = true

    // 若插件扩展条目声明了按需多模态附图（如实时画布 PNG 预览），在发送前解析并合并
    const extraAttachments: ChatAttachmentDto[] = []
    if (prompt.pluginContributions && prompt.pluginContributions.length > 0) {
      for (const item of prompt.pluginContributions) {
        if (!item.resolveAttachments) continue
        // eslint-disable-next-line no-await-in-loop
        const resolved = await Promise.resolve(item.resolveAttachments()).catch(() => [])
        for (const attachment of resolved) {
          extraAttachments.push(attachment)
        }
      }
    }
    const mergedAttachments = [...prompt.attachments, ...extraAttachments]
    const uiAttachments =
      mergedAttachments.length > 0
        ? markRaw(
            mergedAttachments.map((att) => ({
              ...att,
              dataUrl: toLightweightBlobUrl(att.dataUrl, att.mediaType),
            }))
          )
        : undefined

    messages.value.push({
      id: crypto.randomUUID(),
      role: 'user',
      content: prompt.text,
      status: 'done',
      phase: 'finished',
      steps: [],
      startedAt: Date.now(),
      references: prompt.references ? markRaw([...prompt.references]) : undefined,
      pluginContributions: prompt.pluginContributions
        ? markRaw(
            prompt.pluginContributions.map((item) => ({
              id: item.id,
              label: item.label,
              tooltip: item.tooltip,
            }))
          )
        : undefined,
      attachments: uiAttachments,
    })
    messages.value.push({
      id: crypto.randomUUID(),
      role: 'assistant',
      content: '',
      status: 'streaming',
      phase: 'thinking',
      steps: [],
      startedAt: Date.now(),
    })

    // 必须拿数组里的代理对象：直接改 push 进去的原始对象不会触发更新
    const reply = messages.value[messages.value.length - 1]
    taskReporter?.reportThinking()

    // 流式增量按帧合批（rAF batching）：避免逐 token 触发响应式更新、setElementText 与 clearTimeout 抖动
    let pendingContent = ''
    let pendingThought = ''
    let flushRaf = 0

    function flushBufferedDeltas() {
      if (flushRaf) {
        cancelAnimationFrame(flushRaf)
        flushRaf = 0
      }
      if (pendingThought.length > 0) {
        const chunk = pendingThought
        pendingThought = ''
        const step = lastRunningStep(reply, 'thought')
        if (step) step.content += chunk
        else reply.steps.push({ id: crypto.randomUUID(), kind: 'thought', status: 'running', content: chunk })
      }
      if (pendingContent.length > 0) {
        const chunk = pendingContent
        pendingContent = ''
        closeRunningSteps(reply, 'thought')
        reply.content += chunk
        if (reply.phase !== 'generating') {
          reply.phase = 'generating'
          taskReporter?.reportGenerating()
        }
      }
    }

    function scheduleDeltaFlush() {
      if (flushRaf) return
      flushRaf = requestAnimationFrame(() => {
        flushRaf = 0
        flushBufferedDeltas()
      })
    }

    const handlers: AgentTurnHandlers = {
      thoughtStart(thought) {
        flushBufferedDeltas()
        closeRunningSteps(reply, 'thought')
        reply.steps.push({ id: crypto.randomUUID(), kind: 'thought', status: 'running', content: thought })
        reply.phase = 'thinking'
        taskReporter?.reportThinking()
      },
      thoughtDelta(thought) {
        pendingThought += thought
        scheduleDeltaFlush()
      },
      toolStart(callId, name, args) {
        flushBufferedDeltas()
        closeRunningSteps(reply, 'thought')
        reply.steps.push({
          id: crypto.randomUUID(),
          kind: 'tool',
          status: 'running',
          content: '',
          toolName: name,
          callId,
          args: freezeRawObject(args),
        })
        reply.phase = 'tool_running'
        taskReporter?.reportToolCall(name)
      },
      toolResult(callId, result, failed, change, images) {
        const step =
          reply.steps.find((candidate) => candidate.kind === 'tool' && candidate.callId === callId) ??
          lastRunningStep(reply, 'tool')

        if (step) {
          step.status = failed ? 'failed' : 'completed'
          step.result = truncateUiText(result, MAX_UI_STEP_RESULT_CHARS)
          if (change) step.change = compactChangeSnapshot(change)
          if (images?.length) {
            step.images = markRaw(
              images.map((img) => ({
                ...img,
                dataUrl: toLightweightBlobUrl(img.dataUrl, img.mediaType),
              }))
            )
          }
        }

        // 命令不改单一路径，可能建目录、装依赖、跑构建；文件树必须整体重读
        if (!failed && step?.toolName === COMMAND_TOOL_NAME) onWorkspaceChange?.()

        const runningTool = reply.steps.find(
          (candidate) => candidate.kind === 'tool' && candidate.status === 'running'
        )
        if (runningTool?.toolName) {
          reply.phase = 'tool_running'
          taskReporter?.reportToolCall(runningTool.toolName)
        } else {
          reply.phase = 'thinking'
          taskReporter?.reportThinking()
        }
      },
      fileChanged(change) {
        onFileChange?.(change)
      },
      planRequested(plan) {
        flushBufferedDeltas()
        closeRunningSteps(reply)
        reply.plan = markRaw(plan)
        reply.planDecision = undefined
        reply.submittingPlan = false
        taskReporter?.reportPlanWaiting(plan.title)
      },
      planResolved(decision) {
        reply.planDecision = markRaw(decision)
        reply.submittingPlan = false
        if (decision.approved) {
          taskReporter?.reportThinking()
        }
      },
      studyPlanRequested(plan) {
        flushBufferedDeltas()
        closeRunningSteps(reply)
        reply.studyPlan = markRaw(plan)
        reply.studyPlanDecision = undefined
        reply.submittingStudyPlan = false
        taskReporter?.reportPlanWaiting(plan.learningObjective)
      },
      studyPlanResolved(decision) {
        reply.studyPlanDecision = markRaw(decision)
        reply.submittingStudyPlan = false
        if (decision.approved) {
          taskReporter?.reportThinking()
        }
      },
      studyStateUpdated(nextState) {
        studyState.value = markRaw(nextState)
      },
      interviewSetupRequested(setup) {
        flushBufferedDeltas()
        closeRunningSteps(reply)
        reply.interviewSetup = markRaw(setup)
        reply.interviewSetupDecision = undefined
        reply.submittingInterviewSetup = false
        taskReporter?.reportPlanWaiting(setup.title)
      },
      interviewSetupResolved(decision) {
        reply.interviewSetupDecision = markRaw(decision)
        reply.submittingInterviewSetup = false
        if (decision.approved) {
          taskReporter?.reportThinking()
        }
      },
      interviewStateUpdated(nextState) {
        interviewState.value = markRaw(nextState)
      },
      delta(delta) {
        pendingContent += delta
        scheduleDeltaFlush()
      },
    }

    const controller = new AbortController()
    currentAbort = controller

    try {
      // 新建还是续写由会话服务决定：有当前会话就沿用，没有就按首句建一条
      const conversationId = await session.ensureConversation(prompt.text || '图片')
      activeId.value = conversationId

      await streamAgentTurn(
        {
          ...context,
          conversationId,
          prompt: prompt.text,
          mode: prompt.mode ?? mode.value,
          references: prompt.references,
          pluginContributions: prompt.pluginContributions,
          attachments: mergedAttachments,
        },
        handlers,
        controller.signal
      )
      flushBufferedDeltas()
      closeRunningSteps(reply)
      reply.status = 'done'
      reply.phase = 'finished'
      reply.durationMs = Date.now() - reply.startedAt
      taskReporter?.reportFinished(reply.content)
    } catch (error) {
      flushBufferedDeltas()
      closeRunningSteps(reply)
      if (controller.signal.aborted) {
        reply.status = 'done'
        reply.phase = 'finished'
        taskReporter?.clear()
      } else {
        reply.status = 'failed'
        reply.phase = 'error'
        reply.error = error instanceof Error ? error.message : String(error)
        taskReporter?.reportFailed(reply.error)
      }
      reply.durationMs = Date.now() - reply.startedAt
    } finally {
      if (currentAbort === controller) currentAbort = null
      isRunning.value = false

      // 落库后标题（首句）和排序都会变，列表要跟着刷
      void refreshConversations().catch(() => undefined)
    }
  }

  async function decidePlan(messageId: string, decision: MafPlanDecisionDto) {
    const target = messages.value.find((item) => item.id === messageId)
    if (!target?.plan || target.submittingPlan) return
    target.submittingPlan = true
    try {
      const accepted = await submitAgentPlanDecision({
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

  async function decideStudyPlan(messageId: string, input: MafStudyPlanDecisionInput) {
    const target = messages.value.find((item) => item.id === messageId)
    if (!target?.studyPlan || target.submittingStudyPlan) return
    target.submittingStudyPlan = true
    try {
      const accepted = await submitAgentStudyDecision(input)
      if (accepted) {
        target.studyPlanDecision = markRaw({
          approved: input.approved,
          skippedUnitIds: input.skippedUnitIds ?? null,
          startUnitId: input.startUnitId ?? null,
          customInput: input.customInput ?? null,
        })
        if (input.approved) {
          taskReporter?.reportThinking()
        } else {
          taskReporter?.clear()
        }
      }
    } finally {
      target.submittingStudyPlan = false
    }
  }

  async function decideInterviewSetup(messageId: string, input: MafInterviewSetupDecisionInput) {
    const target = messages.value.find((item) => item.id === messageId)
    if (!target?.interviewSetup || target.submittingInterviewSetup) return
    target.submittingInterviewSetup = true
    try {
      const accepted = await submitAgentInterviewSetup(input)
      if (accepted) {
        target.interviewSetupDecision = markRaw({
          approved: input.approved,
          questionCount: input.questionCount,
          mixMode: input.mixMode,
          customInput: input.customInput ?? null,
        })
        if (input.approved) {
          taskReporter?.reportThinking()
        } else {
          taskReporter?.clear()
        }
      }
    } finally {
      target.submittingInterviewSetup = false
    }
  }

  return {
    messages,
    isRunning,
    mode,
    studyState,
    interviewState,
    conversations,
    activeId,
    loadingHistory,
    historyError,
    bindTaskReporter,
    send,
    decidePlan,
    decideStudyPlan,
    decideInterviewSetup,
    stop,
    open,
    restore,
    startNew,
    reset,
    refreshConversations,
  }
})
