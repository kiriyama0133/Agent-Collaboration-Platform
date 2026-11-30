/** 与 MafService.Application.Boundaries.Conversations.ChatStreamEvent 对应 */
export type ChatStreamEventName =
  | 'turn_started'
  | 'thought_start'
  | 'thought_delta'
  | 'message_delta'
  | 'tool_call'
  | 'tool_result'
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
