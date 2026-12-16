import {
  clampAgentLimits,
  DEFAULT_AGENT_LIMITS,
  hasDesktopBridge,
  type AgentLimits,
  type AppSettings,
} from '@agent/platform'
import {
  isMafError,
  type ChatStreamEvent,
  type ConversationDto,
  type ConversationMessageDto,
  type MafAgentMode,
  type MafPlanDecisionDto,
  type MafPlanDecisionInput,
  type MafPlanProposalDto,
} from '@kiriyama-agent/remote-sdk'
import { MICRO_APP_IDS, toOutcome, toolRegistry, type AgentImage } from '@agent/tools'
import openPencilDesignSkill from '../../../../tools/openpencil-plugin/skills/openpencil-design/SKILL.md?raw'
import { resetStyleGuideSession, setStyleGuideSession } from './designStyleGuides'
import { formatMentionsContextBlock, type MentionedLayerRef } from './designMentions'
import { ensureOpenPencilToolsRegistered } from './designTools'
import { getMafClient } from './mafRuntime'

async function resolveDesignLimits(): Promise<AgentLimits> {
  const settingsBridge = hasDesktopBridge()
    ? (window as { agentBridge?: { settings?: { get(): Promise<AppSettings> } } }).agentBridge?.settings
    : undefined
  if (!settingsBridge) return DEFAULT_AGENT_LIMITS

  const current = await settingsBridge.get().catch(() => undefined)
  return current ? clampAgentLimits(current.design) : DEFAULT_AGENT_LIMITS
}

export function describeDesignAgentError(error: unknown): string {
  if (isMafError(error)) {
    return error.message
  }
  return error instanceof Error ? error.message : 'Design Agent 执行失败'
}

export interface DesignAgentHandlers {
  thoughtStart(text: string): void
  thoughtDelta(text: string): void
  toolStart(callId: string, name: string, args: Record<string, unknown>): void
  toolResult(callId: string, result: string, failed: boolean, images?: AgentImage[]): void
  planRequested(plan: MafPlanProposalDto): void
  planResolved(decision: MafPlanDecisionDto): void
  delta(text: string): void
}

export async function submitDesignPlanDecision(input: MafPlanDecisionInput): Promise<boolean> {
  return getMafClient().submitPlanDecision(input)
}

export function designAgentIdOf(canvasId: string): string {
  return `openpencil:${canvasId}`
}

async function syncCanvasTools(canvasId: string): Promise<void> {
  ensureOpenPencilToolsRegistered()
  const client = getMafClient()
  if (!client.bridge.isAvailable) return

  // 仅上报声明允许注入到 remote-design 的工具，避免跨微应用泄漏工具集
  await client.registerClientTools(
    designAgentIdOf(canvasId),
    toolRegistry.getDefinitions(MICRO_APP_IDS.design)
  )
}

export async function listDesignConversations(canvasId: string): Promise<ConversationDto[]> {
  const client = getMafClient()
  if (!client.bridge.isAvailable) return []
  await syncCanvasTools(canvasId)
  return client.listConversations({ agentId: designAgentIdOf(canvasId) })
}

export async function loadDesignConversationMessages(
  conversationId: string
): Promise<ConversationMessageDto[]> {
  return getMafClient().getMessages(conversationId)
}

export async function runDesignAgentTurn(
  canvasId: string,
  canvasName: string,
  conversationId: string | null,
  prompt: string,
  handlers: DesignAgentHandlers,
  signal?: AbortSignal,
  mentions: MentionedLayerRef[] = [],
  mode: MafAgentMode = 'agent'
): Promise<string> {
  const agentId = designAgentIdOf(canvasId)
  const client = getMafClient()

  await syncCanvasTools(canvasId)
  if (signal?.aborted) return conversationId ?? ''

  const isFirstTurn = !conversationId
  const titleSeed =
    prompt.trim() || (mentions[0] ? `@${mentions[0].name}` : '') || canvasName
  const activeConversationId =
    conversationId ??
    (await client.createConversation(titleSeed.slice(0, 30), agentId)).id
  if (signal?.aborted) return activeConversationId

  setStyleGuideSession(activeConversationId)
  if (isFirstTurn) resetStyleGuideSession(activeConversationId)

  const mentionsContext = formatMentionsContextBlock(mentions)
  const skillContext = isFirstTurn ? `\n\n<design_skill>\n${openPencilDesignSkill.trim()}\n</design_skill>` : ''
  const enrichedPrompt = `${prompt.trim()}\n\n[当前 OpenPencil 画布：${canvasName} (${canvasId})，开始绘制前请先按需调用 pencil_get_style_guide 读取对应风格规范]${mentionsContext}${skillContext}`

  const limits = await resolveDesignLimits()
  const inflightTools = new Set<Promise<void>>()

  try {
    for await (const event of client.streamChat(
      {
        conversationId: activeConversationId,
        prompt: enrichedPrompt,
        maxRounds: limits.maxRounds,
        maxContextTokens: limits.maxContextTokens > 0 ? limits.maxContextTokens : null,
        mode,
        attachments: [],
      },
      signal
    )) {
      if (signal?.aborted) break
      handleEvent(event, handlers, inflightTools, signal)
    }
  } finally {
    if (inflightTools.size > 0) {
      await Promise.allSettled(inflightTools)
    }
  }

  return activeConversationId
}

function handleEvent(
  event: ChatStreamEvent,
  handlers: DesignAgentHandlers,
  inflightTools: Set<Promise<void>>,
  signal?: AbortSignal
): void {
  switch (event.event) {
    case 'thought_start':
      handlers.thoughtStart(event.content ?? '')
      return
    case 'thought_delta':
      handlers.thoughtDelta(event.content ?? '')
      return
    case 'message_delta':
      handlers.delta(event.content ?? '')
      return
    case 'tool_call': {
      // 并行执行画布工具并并行回传结果
      const task = executeToolCall(event, handlers, signal).finally(() => {
        inflightTools.delete(task)
      })
      inflightTools.add(task)
      return
    }
    case 'tool_result':
      handlers.toolResult(event.toolCallId ?? '', event.result ?? '', event.failed === true)
      return
    case 'plan_approval_requested':
      if (event.plan) handlers.planRequested(event.plan)
      return
    case 'plan_approval_resolved':
      if (event.planDecision) handlers.planResolved(event.planDecision)
      return
    case 'error':
      throw new Error(event.message ?? 'Design Agent 执行失败')
    default:
      return
  }
}

async function executeToolCall(
  event: ChatStreamEvent,
  handlers: DesignAgentHandlers,
  signal?: AbortSignal
): Promise<void> {
  const callId = event.toolCallId ?? ''
  const name = event.toolName ?? ''
  const args = (event.args ?? {}) as Record<string, unknown>

  handlers.toolStart(callId, name, args)

  const tool = toolRegistry.get(name, MICRO_APP_IDS.design)
  let content: string
  let images: AgentImage[] | undefined
  let failed = false

  if (!tool) {
    content = `本端未注册工具：${name}`
    failed = true
  } else {
    try {
      const outcome = toOutcome(await tool.execute(args))
      content = outcome.content
      images = outcome.images
    } catch (error) {
      content = error instanceof Error ? error.message : String(error)
      failed = true
    }
  }

  handlers.toolResult(callId, content, failed, images)
  if (signal?.aborted) return
  await getMafClient()
    .submitToolResult(callId, content, failed, images ?? [])
    .catch(() => false)
}
