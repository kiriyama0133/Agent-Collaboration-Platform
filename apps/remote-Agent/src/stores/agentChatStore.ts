import { ref } from 'vue'
import { defineStore } from 'pinia'
import type {
  ChatAttachmentDto,
  ConversationDto,
  ConversationMessageDto,
  ChatTraceStepDto,
  MafAgentMode,
  MafPlanDecisionDto,
  MafPlanProposalDto,
  PluginPromptContribution,
} from '@kiriyama-agent/remote-sdk'
import type { AgentFileChange, AgentImage } from '@agent/tools'
import {
  streamAgentTurn,
  submitAgentPlanDecision,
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
}

/** 历史里的步骤已经结束，不存在「进行中」；失败态照实保留，便于回看当时哪步炸了 */
function toSteps(steps?: ChatTraceStepDto[] | null): AgentStep[] {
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
    attachments: message.attachments?.map((item) => ({ ...item, dataUrl: item.dataUrl ?? '' })),
  }
}

export const useAgentChatStore = defineStore('remote-agent-chat', () => {
  const messages = ref<AgentMessage[]>([])
  const isRunning = ref(false)
  const mode = ref<MafAgentMode>('agent')
  let currentAbort: AbortController | null = null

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
    messages.value = []
    isRunning.value = false
    conversations.value = []
    activeId.value = undefined
    historyError.value = undefined
    session.resetConversation()
  }

  /** 新对话：列表留着，只是不再指向任何一条已落库的会话 */
  function startNew() {
    messages.value = []
    activeId.value = undefined
    historyError.value = undefined
    session.resetConversation()
  }

  /** 打开历史会话；本轮正在跑时不允许切，否则流会写进另一条会话 */
  async function open(id: string) {
    if (isRunning.value || id === activeId.value) return

    loadingHistory.value = true
    historyError.value = undefined

    try {
      const history = await session.openConversation(id)
      activeId.value = id
      messages.value = history.map(toMessage)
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
        return
      }

      const history = await session.openConversation(targetId)
      activeId.value = targetId
      messages.value = history.map(toMessage)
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

    messages.value.push({
      id: crypto.randomUUID(),
      role: 'user',
      content: prompt.text,
      status: 'done',
      phase: 'finished',
      steps: [],
      startedAt: Date.now(),
      references: prompt.references,
      pluginContributions: prompt.pluginContributions?.map((item) => ({
        id: item.id,
        label: item.label,
        tooltip: item.tooltip,
      })),
      attachments: mergedAttachments,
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

    const handlers: AgentTurnHandlers = {
      thoughtStart(thought) {
        closeRunningSteps(reply, 'thought')
        reply.steps.push({ id: crypto.randomUUID(), kind: 'thought', status: 'running', content: thought })
        reply.phase = 'thinking'
      },
      thoughtDelta(thought) {
        const step = lastRunningStep(reply, 'thought')
        if (step) step.content += thought
        else reply.steps.push({ id: crypto.randomUUID(), kind: 'thought', status: 'running', content: thought })
      },
      toolStart(callId, name, args) {
        closeRunningSteps(reply, 'thought')
        reply.steps.push({
          id: crypto.randomUUID(),
          kind: 'tool',
          status: 'running',
          content: '',
          toolName: name,
          callId,
          args,
        })
        reply.phase = 'tool_running'
      },
      toolResult(callId, result, failed, change, images) {
        const step =
          reply.steps.find((candidate) => candidate.kind === 'tool' && candidate.callId === callId) ??
          lastRunningStep(reply, 'tool')

        if (step) {
          step.status = failed ? 'failed' : 'completed'
          step.result = result
          if (change) step.change = change
          if (images?.length) step.images = images
        }

        // 命令不改单一路径，可能建目录、装依赖、跑构建；文件树必须整体重读
        if (!failed && step?.toolName === COMMAND_TOOL_NAME) onWorkspaceChange?.()

        const hasRunningTools = reply.steps.some(
          (candidate) => candidate.kind === 'tool' && candidate.status === 'running'
        )
        reply.phase = hasRunningTools ? 'tool_running' : 'thinking'
      },
      fileChanged(change) {
        onFileChange?.(change)
      },
      planRequested(plan) {
        closeRunningSteps(reply)
        reply.plan = plan
        reply.planDecision = undefined
        reply.submittingPlan = false
      },
      planResolved(decision) {
        reply.planDecision = decision
        reply.submittingPlan = false
      },
      delta(delta) {
        closeRunningSteps(reply, 'thought')
        reply.content += delta
        reply.phase = 'generating'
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
      closeRunningSteps(reply)
      reply.status = 'done'
      reply.phase = 'finished'
      reply.durationMs = Date.now() - reply.startedAt
    } catch (error) {
      closeRunningSteps(reply)
      if (controller.signal.aborted) {
        reply.status = 'done'
        reply.phase = 'finished'
      } else {
        reply.status = 'failed'
        reply.phase = 'error'
        reply.error = error instanceof Error ? error.message : String(error)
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
      }
    } finally {
      target.submittingPlan = false
    }
  }

  return {
    messages,
    isRunning,
    mode,
    conversations,
    activeId,
    loadingHistory,
    historyError,
    send,
    decidePlan,
    stop,
    open,
    restore,
    startNew,
    reset,
    refreshConversations,
  }
})
