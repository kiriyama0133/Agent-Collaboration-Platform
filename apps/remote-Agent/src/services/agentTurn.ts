import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'
import { toOutcome, type AgentFileChange, type AgentImage } from '@agent/tools'
import type {
  AgentChatStreamEvent,
  MafAgentMode,
  MafInterviewSetupDecisionDto,
  MafInterviewSetupDecisionInput,
  MafInterviewSetupProposalDto,
  MafInterviewStateDto,
  MafPlanDecisionDto,
  MafPlanDecisionInput,
  MafPlanProposalDto,
  MafStudyPlanDecisionDto,
  MafStudyPlanDecisionInput,
  MafStudyPlanProposalDto,
  MafStudyStateDto,
} from '../contracts/maf'
import type { PluginPromptContribution } from '../contracts/slots'
import { getTool, resolveAgentLimits, syncTools } from './agentSession'
import { getMafClient } from './mafRuntime'

export interface AgentTurnContext {
  conversationId: string
  prompt: string
  mode?: MafAgentMode
  references?: string[]
  pluginContributions?: PluginPromptContribution[]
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
  studyPlanRequested?(plan: MafStudyPlanProposalDto): void
  studyPlanResolved?(decision: MafStudyPlanDecisionDto): void
  studyStateUpdated?(state: MafStudyStateDto): void
  interviewSetupRequested?(setup: MafInterviewSetupProposalDto): void
  interviewSetupResolved?(decision: MafInterviewSetupDecisionDto): void
  interviewStateUpdated?(state: MafInterviewStateDto): void
  delta(text: string): void
  fileChanged(change: AgentFileChange): void
}

export interface AgentPrompt {
  text: string
  mode?: MafAgentMode
  references: string[]
  pluginContributions?: PluginPromptContribution[]
  attachments: ChatAttachmentDto[]
}

export async function submitAgentPlanDecision(input: MafPlanDecisionInput): Promise<boolean> {
  const res = await getMafClient().invoke<{ accepted: boolean }>('Chat.submitPlanDecision', {
    requestId: input.requestId,
    approved: input.approved,
    selectedOptionId: input.selectedOptionId ?? null,
    selectedOptionLabel: input.selectedOptionLabel ?? null,
    customInput: input.customInput ?? null,
  })
  return res.accepted
}

export async function submitAgentStudyDecision(input: MafStudyPlanDecisionInput): Promise<boolean> {
  const res = await getMafClient().invoke<{ accepted: boolean }>('Chat.submitStudyDecision', {
    requestId: input.requestId,
    approved: input.approved,
    skippedUnitIds: input.skippedUnitIds ?? null,
    startUnitId: input.startUnitId ?? null,
    customInput: input.customInput ?? null,
  })
  return res.accepted
}

export async function loadAgentStudyState(conversationId: string): Promise<MafStudyStateDto | null> {
  const client = getMafClient()
  if (!client.bridge.isAvailable) return null
  return client
    .invoke<MafStudyStateDto | null>('Conversations.getStudyState', { conversationId })
    .catch(() => null)
}

export async function submitAgentInterviewSetup(input: MafInterviewSetupDecisionInput): Promise<boolean> {
  const res = await getMafClient().invoke<{ accepted: boolean }>('Chat.submitInterviewSetup', {
    requestId: input.requestId,
    approved: input.approved,
    questionCount: input.questionCount,
    mixMode: input.mixMode,
    customInput: input.customInput ?? null,
  })
  return res.accepted
}

export async function loadAgentInterviewState(conversationId: string): Promise<MafInterviewStateDto | null> {
  const client = getMafClient()
  if (!client.bridge.isAvailable) return null
  return client
    .invoke<MafInterviewStateDto | null>('Conversations.getInterviewState', { conversationId })
    .catch(() => null)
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
        contextOptions: {
          enableSummarization: limits.enableSummarization,
          summaryModelMode: limits.summaryModelMode,
          maxContextTokens: limits.maxContextTokens > 0 ? limits.maxContextTokens : null,
          compressionThresholdTokens:
            limits.compressionThresholdTokens > 0 ? limits.compressionThresholdTokens : null,
        },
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
  if (context.pluginContributions && context.pluginContributions.length > 0) {
    notes.push(
      `[引用扩展上下文]\n${context.pluginContributions
        .map((item) => `- ${item.promptNote}`)
        .join('\n')}`
    )
  }
  if (context.filePath) notes.push(`[当前打开的文件：${context.filePath}]`)

  const body =
    context.prompt.trim() ||
    ((context.attachments?.length ?? 0) > 0 || (context.pluginContributions?.length ?? 0) > 0
      ? '（见引用上下文/附图）'
      : '')

  return notes.length > 0 ? `${body}\n\n${notes.join('\n\n')}` : body
}

function handleEvent(
  event: AgentChatStreamEvent,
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
    case 'study_plan_requested':
      if (event.studyPlan) handlers.studyPlanRequested?.(event.studyPlan)
      return
    case 'study_plan_resolved':
      if (event.studyPlanDecision) handlers.studyPlanResolved?.(event.studyPlanDecision)
      return
    case 'study_state_updated':
      if (event.studyState) handlers.studyStateUpdated?.(event.studyState)
      return
    case 'interview_setup_requested':
      if (event.interviewSetup) handlers.interviewSetupRequested?.(event.interviewSetup)
      return
    case 'interview_setup_resolved':
      if (event.interviewSetupDecision) handlers.interviewSetupResolved?.(event.interviewSetupDecision)
      return
    case 'interview_state_updated':
      if (event.interviewState) handlers.interviewStateUpdated?.(event.interviewState)
      return
    case 'error':
      throw new Error(event.message ?? 'Agent 执行失败')
    default:
      return
  }
}

async function runTool(
  event: AgentChatStreamEvent,
  handlers: AgentTurnHandlers,
  signal?: AbortSignal
): Promise<void> {
  const callId = event.toolCallId ?? ''
  const name = event.toolName ?? ''
  const args = (event.args ?? {}) as Record<string, unknown>

  const tool = getTool(name)
  // 原生服务端工具（如 get_current_time / web_search / C# Native MCP 工具）在 C# 内直接执行并通过 tool_result 回推
  if (!tool) {
    handlers.toolStart(callId, name, args)
    return
  }

  handlers.toolStart(callId, name, args)

  let content: string
  let change: AgentFileChange | undefined
  let images: AgentImage[] | undefined
  let failed = false

  try {
    const outcome = toOutcome(await tool.execute(args))
    content = outcome.content
    change = outcome.change
    images = outcome.images
  } catch (error) {
    content = error instanceof Error ? error.message : String(error)
    failed = true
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
