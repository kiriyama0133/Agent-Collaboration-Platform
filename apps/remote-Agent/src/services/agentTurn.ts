import type {
  ChatAttachmentDto,
  ChatStreamEvent,
  MafAgentMode,
  MafPlanDecisionDto,
  MafPlanDecisionInput,
  MafPlanProposalDto,
} from '@kiriyama-agent/remote-sdk'
import { toOutcome, type AgentFileChange, type AgentImage } from '@agent/tools'
import { getTool, resolveAgentLimits, syncTools } from './agentSession'
import type { CanvasReference } from './canvasMentions'
import { getMafClient } from './mafRuntime'

export interface AgentTurnContext {
  conversationId: string
  prompt: string
  mode?: MafAgentMode
  references?: string[]
  canvasReferences?: CanvasReference[]
  attachments?: ChatAttachmentDto[]
  filePath?: string
  fileName?: string
}

export interface AgentTurnHandlers {
  thoughtStart(text: string): void
  thoughtDelta(text: string): void
  toolStart(callId: string, name: string, args: Record<string, unknown>): void
  toolResult(callId: string, result: string, failed: boolean, change?: AgentFileChange, images?: AgentImage[]): void
  planRequested(plan: MafPlanProposalDto): void
  planResolved(decision: MafPlanDecisionDto): void
  delta(text: string): void
  fileChanged(change: AgentFileChange): void
}

export interface AgentPrompt {
  text: string
  mode?: MafAgentMode
  references: string[]
  canvasReferences?: CanvasReference[]
  attachments: ChatAttachmentDto[]
}

export async function submitAgentPlanDecision(input: MafPlanDecisionInput): Promise<boolean> {
  return getMafClient().submitPlanDecision(input)
}

export async function streamAgentTurn(
  context: AgentTurnContext,
  handlers: AgentTurnHandlers,
  signal?: AbortSignal
): Promise<void> {
  await syncTools()
  if (signal?.aborted) return
  const limits = await resolveAgentLimits()
  if (signal?.aborted) return

  const client = getMafClient()
  const inflightTools = new Set<Promise<void>>()

  try {
    for await (const event of client.streamChat(
      {
        conversationId: context.conversationId,
        prompt: buildPrompt(context),
        maxRounds: limits.maxRounds,
        maxContextTokens: limits.maxContextTokens > 0 ? limits.maxContextTokens : null,
        mode: context.mode ?? 'agent',
        attachments: context.attachments ?? [],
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
}

function buildPrompt(context: AgentTurnContext): string {
  const notes: string[] = []

  if (context.references && context.references.length > 0) {
    notes.push(`[引用文件]\n${context.references.map((path) => `- ${path}`).join('\n')}`)
  }
  if (context.canvasReferences && context.canvasReferences.length > 0) {
    notes.push(
      `[引用 OpenPencil 画布]\n${context.canvasReferences
        .map((item) => `- ${item.name} (canvasId: ${item.id})`)
        .join('\n')}\n请优先一次性调用 pencil_get_design_bundle 同步读取画布的完整层级结构树、语义 Token、SVG 代码与视觉预览图，无需逐个节点反复查询。`
    )
  }
  if (context.filePath) notes.push(`[当前打开的文件：${context.filePath}]`)

  const body =
    context.prompt.trim() ||
    ((context.attachments?.length ?? 0) > 0 || (context.canvasReferences?.length ?? 0) > 0
      ? '（见引用画布/附图）'
      : '')

  return notes.length > 0 ? `${body}\n\n${notes.join('\n\n')}` : body
}

function handleEvent(
  event: ChatStreamEvent,
  handlers: AgentTurnHandlers,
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
      // 并行启动工具并并行回传结果，不阻塞下一条并发 tool_call 事件拉取
      const task = runTool(event, handlers, signal).finally(() => {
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
      throw new Error(event.message ?? 'Agent 执行失败')
    default:
      return
  }
}

async function runTool(
  event: ChatStreamEvent,
  handlers: AgentTurnHandlers,
  signal?: AbortSignal
): Promise<void> {
  const callId = event.toolCallId ?? ''
  const name = event.toolName ?? ''
  const args = (event.args ?? {}) as Record<string, unknown>

  const tool = getTool(name)
  // 原生服务端工具（如 get_current_time / web_search）在 C# 内直接执行并通过 tool_result 回推，前端仅登记步骤，不回传 submitToolResult
  if (!tool && (name === 'get_current_time' || name === 'web_search')) {
    handlers.toolStart(callId, name, args)
    return
  }

  handlers.toolStart(callId, name, args)

  let content: string
  let change: AgentFileChange | undefined
  let images: AgentImage[] | undefined
  let failed = false

  if (!tool) {
    content = `本端没有名为 ${name} 的工具`
    failed = true
  } else {
    try {
      const outcome = toOutcome(await tool.execute(args))
      content = outcome.content
      change = outcome.change
      images = outcome.images
    } catch (error) {
      content = error instanceof Error ? error.message : String(error)
      failed = true
    }
  }

  if (change) handlers.fileChanged(change)
  handlers.toolResult(callId, content, failed, change, images)

  if (signal?.aborted) return

  const accepted = await getMafClient()
    .submitToolResult(callId, content, failed, images ?? [])
    .catch(() => false)
  if (!accepted && !signal?.aborted) {
    console.warn(`[agent] 运行时丢弃了已过期的工具结果：${callId}`)
  }
}
