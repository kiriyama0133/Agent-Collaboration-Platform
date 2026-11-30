/** 与 MafService.Domain.Conversations.TokenUsage 对应；cached 是 input 的子集，reasoning 是 output 的子集 */
export interface ChatUsage {
  inputTokens: number
  outputTokens: number
  cachedInputTokens: number
  reasoningTokens: number
}

/** 与 MafService.Application.Boundaries.Conversations.ChatStreamEvent 对应 */
export type ChatStreamEventName =
  | 'turn_started'
  | 'thought_start'
  | 'thought_delta'
  | 'message_delta'
  | 'tool_call'
  | 'tool_result'
  | 'usage'
  | 'turn_finished'
  | 'error'

export interface ChatStreamEvent {
  event: ChatStreamEventName
  content?: string
  toolCallId?: string
  toolName?: string
  args?: unknown
  result?: string
  durationMs?: number
  failed?: boolean
  code?: string
  message?: string
  model?: string
  /** usage 事件：第几次模型请求（0 起）与本轮真实用量 */
  round?: number
  inputTokens?: number
  outputTokens?: number
  cachedInputTokens?: number
  reasoningTokens?: number
  /** turn_started 事件：发请求前的上下文预算快照 */
  estimatedInputTokens?: number
  budgetTokens?: number
  droppedMessages?: number
}

/** 落库的 trace 步骤（历史会话回放用），与后端 ChatTraceStep 对应 */
export interface ChatTraceStepDto {
  kind: 'thought' | 'tool'
  content?: string | null
  toolName?: string | null
  args?: unknown
  result?: string | null
  durationMs?: number
  failed?: boolean
}
