/**
 * 进程内 Agent 运行时（MAF）数据契约、错误信封与通道常量（纯模型，无桥接实现）。
 */

export interface ChatUsage {
  inputTokens: number
  outputTokens: number
  cachedInputTokens: number
  reasoningTokens: number
}

/** 通用流式事件名；各微应用可在自己的契约层扩展专属事件名（如 plan / study 等） */
export type CoreChatStreamEventName =
  | 'turn_started'
  | 'thought_start'
  | 'thought_delta'
  | 'message_delta'
  | 'tool_call'
  | 'tool_result'
  | 'usage'
  | 'turn_finished'
  | 'error'
  /** 助手消息已落库，会话列表的标题与排序都变了；不是对话内容，由客户端转成广播 */
  | 'conversations_changed'

export type ChatStreamEventName = CoreChatStreamEventName | (string & {})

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
  round?: number
  inputTokens?: number
  outputTokens?: number
  cachedInputTokens?: number
  reasoningTokens?: number
  estimatedInputTokens?: number
  budgetTokens?: number
  droppedMessages?: number
  /** 供具体微应用透传专属事件负载，平台层不解释 */
  [key: string]: unknown
}

export interface ChatTraceStepDto {
  kind: 'thought' | 'tool'
  content?: string | null
  toolName?: string | null
  args?: unknown
  result?: string | null
  durationMs?: number
  failed?: boolean
}

export interface ChatAttachmentDto {
  name: string
  mediaType: string
  dataUrl: string
  size: number
}

export interface ConversationDto {
  id: string
  title: string
  isPinned: boolean
  agentId: string
  userId: string | null
  tenantId: string | null
  modelId: string
  lastSequence: number
  status: number
  createdAt: string
  updatedAt: string
}

export interface ConversationMessageDto {
  id: string
  sequence: number
  role: string
  text: string
  attachments?: ChatAttachmentDto[] | null
  steps?: ChatTraceStepDto[] | null
  usage?: ChatUsage | null
  createdAt: string
}

export interface MafToolDeclaration {
  name: string
  description: string
  parameters: Record<string, unknown>
}

export interface MafAiConfigDto {
  endpoint: string
  modelId: string
  hasApiKey: boolean
}

export interface MafAiConfigInput {
  endpoint: string
  apiKey: string
  modelId: string
  timeoutSeconds?: number | null
}

export interface MafSearchConfigDto {
  providerId: string
  endpoint: string
  maxResults: number
  hasApiKey: boolean
}

export interface MafSearchConfigInput {
  providerId: string
  apiKey?: string | null
  endpoint?: string | null
  maxResults: number
}

export interface MafSummaryAiConfigDto {
  mode: 'follow_primary' | 'custom'
  endpoint: string
  modelId: string
  hasApiKey: boolean
}

export interface MafRuntimeSnapshot {
  ai: MafAiConfigDto
  summaryAi?: MafSummaryAiConfigDto
  search: MafSearchConfigDto
}

export type MafMcpTransport = 'stdio' | 'http' | 'sse' | 'streamable-http'
export type MafMcpStatus = 'disabled' | 'idle' | 'connected' | 'error'

export interface MafMcpServerDto {
  id: string
  name: string
  transport: MafMcpTransport
  command?: string | null
  args: string[]
  env: Record<string, string>
  endpoint?: string | null
  headers: Record<string, string>
  enabled: boolean
  status: MafMcpStatus
  toolCount: number
  toolNames: string[]
  lastError?: string | null
}

export interface MafMcpServerInput {
  id?: string | null
  name: string
  transport: MafMcpTransport
  command?: string | null
  args?: string[] | null
  env?: Record<string, string> | null
  endpoint?: string | null
  headers?: Record<string, string> | null
  enabled?: boolean
}

export interface MafConversationListOptions {
  agentId?: string | null
  limit?: number
}

export interface MafContextOptionsDto {
  enableSummarization?: boolean
  summaryModelMode?: 'follow_primary' | 'custom' | null
  summaryProviderId?: string | null
  summaryModelId?: string | null
  maxContextTokens?: number | null
  compressionThresholdTokens?: number | null
}

export interface MafStartChatRequest {
  conversationId: string
  prompt: string
  maxRounds?: number | null
  maxContextTokens?: number | null
  mode?: string | null
  attachments?: ChatAttachmentDto[]
  contextOptions?: MafContextOptionsDto | null
}

export interface MafChatStreamHandle {
  streamId: string
  conversationId: string
  agentId: string
  modelId: string
}

export interface MafErrorDto {
  code: string
  message: string
}

export type MafResult<T> = { ok: true; data: T } | { ok: false; error: MafErrorDto }

/** 默认对话归属标识 */
export const DEFAULT_AGENT_ID = 'maf-assistant'

/** 进程内原生模块的统一 IPC 通道名 */
export const NATIVE_CHANNELS = {
  invoke: 'agent:native:invoke',
} as const
