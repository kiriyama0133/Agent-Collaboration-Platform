import {
  clampAgentLimits,
  DEFAULT_AGENT_LIMITS,
  hasDesktopBridge,
  type AgentLimits,
  type AppSettings,
  type PluginsBridge,
} from '@agent/platform'
import {
  isMafError,
  type ConversationDto,
  type ConversationMessageDto,
} from '@kiriyama-agent/remote-sdk'
import type {
  DesignAgentMode as MafAgentMode,
  DesignChatStreamEvent,
  DesignPlanDecisionDto as MafPlanDecisionDto,
  DesignPlanDecisionInput as MafPlanDecisionInput,
  DesignPlanProposalDto as MafPlanProposalDto,
} from '../contracts/maf'
import {
  MICRO_APP_IDS,
  syncInstalledPluginsToRegistry,
  toOutcome,
  toolRegistry,
  type AgentImage,
} from '@agent/tools'
import { formatMentionsContextBlock, type MentionedLayerRef } from './designMentions'
import { getMafClient } from './mafRuntime'

const OPENPENCIL_PLUGIN_ID = 'com.kiriyama.openpencil-studio'
const OPENPENCIL_SKILL_NAME = 'openpencil-design'
const STYLE_SESSION_KEY = Symbol.for('@agent/openpencil/style-session')

export function setDesignStyleSession(sessionKey: string): void {
  ;(globalThis as Record<PropertyKey, unknown>)[STYLE_SESSION_KEY] = sessionKey || 'default'
}

let activeCanvasIdForSync: string | null = null

toolRegistry.onChange(() => {
  if (!activeCanvasIdForSync) return
  const client = getMafClient()
  if (!client.bridge.isAvailable) return
  void client
    .registerClientTools(
      designAgentIdOf(activeCanvasIdForSync),
      toolRegistry.getDefinitions(MICRO_APP_IDS.design)
    )
    .catch(() => undefined)
})

async function resolveDesignLimits(): Promise<AgentLimits> {
  const settingsBridge = hasDesktopBridge()
    ? (window as { agentBridge?: { settings?: { get(): Promise<AppSettings> } } }).agentBridge
        ?.settings
    : undefined
  if (!settingsBridge) return DEFAULT_AGENT_LIMITS

  const current = await settingsBridge.get().catch(() => undefined)
  return current ? clampAgentLimits(current.design) : DEFAULT_AGENT_LIMITS
}

async function readInstalledOpenPencilSkill(): Promise<string | null> {
  if (!hasDesktopBridge()) return null
  const pluginsBridge = (window as { agentBridge?: { plugins?: PluginsBridge } }).agentBridge
    ?.plugins
  if (!pluginsBridge?.readSkill) return null
  return pluginsBridge.readSkill(OPENPENCIL_PLUGIN_ID, OPENPENCIL_SKILL_NAME).catch(() => null)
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
  const res = await getMafClient().invoke<{ accepted: boolean }>('Chat.submitPlanDecision', {
    requestId: input.requestId,
    approved: input.approved,
    selectedOptionId: input.selectedOptionId ?? null,
    selectedOptionLabel: input.selectedOptionLabel ?? null,
    customInput: input.customInput ?? null,
  })
  return res.accepted
}

export function designAgentIdOf(canvasId: string): string {
  return `openpencil:${canvasId}`
}

async function syncCanvasTools(canvasId: string): Promise<void> {
  activeCanvasIdForSync = canvasId
  if (toolRegistry.getDefinitions(MICRO_APP_IDS.design).length === 0) {
    await syncInstalledPluginsToRegistry()
  }
  const client = getMafClient()
  if (!client.bridge.isAvailable) return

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
  const titleSeed = prompt.trim() || (mentions[0] ? `@${mentions[0].name}` : '') || canvasName
  const activeConversationId =
    conversationId ?? (await client.createConversation(titleSeed.slice(0, 30), agentId)).id
  if (signal?.aborted) return activeConversationId

  ;(globalThis as Record<PropertyKey, unknown>)[STYLE_SESSION_KEY] = activeConversationId

  const mentionsContext = formatMentionsContextBlock(mentions)
  const installedSkill = isFirstTurn ? await readInstalledOpenPencilSkill() : null
  const skillContext = installedSkill
    ? `\n\n<design_skill>\n${installedSkill.trim()}\n</design_skill>`
    : ''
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
  event: DesignChatStreamEvent,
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
  event: DesignChatStreamEvent,
  handlers: DesignAgentHandlers,
  signal?: AbortSignal
): Promise<void> {
  const callId = event.toolCallId ?? ''
  const name = event.toolName ?? ''
  const args = (event.args ?? {}) as Record<string, unknown>

  const tool = toolRegistry.get(name, MICRO_APP_IDS.design)
  // C# 原生内置工具与 Native MCP 工具在原生层执行并自行推送 tool_result，前端仅登记步骤
  if (!tool) {
    handlers.toolStart(callId, name, args)
    return
  }

  handlers.toolStart(callId, name, args)

  let content: string
  let images: AgentImage[] | undefined
  let failed = false

  try {
    const outcome = toOutcome(await tool.execute(args))
    content = outcome.content
    images = outcome.images
  } catch (error) {
    content = error instanceof Error ? error.message : String(error)
    failed = true
  }

  handlers.toolResult(callId, content, failed, images)
  if (signal?.aborted) return
  await getMafClient()
    .submitToolResult(callId, content, failed, images ?? [])
    .catch(() => false)
}
