/**
 * 进程内 Agent 运行时（maf）的调用契约。
 *
 * 对话业务不再是独立后端服务：`apps/packages/maf` 编成 Node-API 模块，由桌面端加载到同一个进程，
 * 库也由它自己开。宿主只转发「方法名 + JSON 载荷」，不认识会话和回合；渲染进程与各微应用
 * 只看到这里的窄接口，拿不到模块本身。
 *
 * 为什么每个方法都回 `MafResult` 而不是直接抛：跨进程的异常只剩一句
 * `Error invoking remote method ...`，自定义字段全丢；而前端要靠 `code` 做本地化。
 * 所以错误也走返回值，`unwrapMaf` 在渲染进程一侧再还原成 `MafError`。
 */

/** 与 Maf.Domain.Conversations.TokenUsage 对应；cached 是 input 的子集，reasoning 是 output 的子集 */
export interface ChatUsage {
  inputTokens: number
  outputTokens: number
  cachedInputTokens: number
  reasoningTokens: number
}

export type MafAgentMode = 'agent' | 'plan'

export interface MafPlanStepDto {
  id: string
  title: string
  description: string
}

export interface MafPlanOptionDto {
  id: string
  label: string
  description: string
  recommended?: boolean
}

export interface MafPlanProposalDto {
  requestId: string
  title: string
  summary: string
  steps: MafPlanStepDto[]
  question: string
  options: MafPlanOptionDto[]
}

export interface MafPlanDecisionDto {
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}

export interface MafPlanDecisionInput {
  requestId: string
  approved: boolean
  selectedOptionId?: string | null
  selectedOptionLabel?: string | null
  customInput?: string | null
}

/** 与 Maf.Application.Boundaries.Conversations.ChatStreamEvent 对应 */
export type ChatStreamEventName =
  | 'turn_started'
  | 'thought_start'
  | 'thought_delta'
  | 'message_delta'
  | 'tool_call'
  | 'tool_result'
  | 'plan_approval_requested'
  | 'plan_approval_resolved'
  | 'usage'
  | 'turn_finished'
  | 'error'
  /** 助手消息已落库，会话列表的标题与排序都变了；不是对话内容，由客户端转成广播 */
  | 'conversations_changed'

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
  /** Plan 模式 Human-in-the-Loop 规划提案与审批结果 */
  plan?: MafPlanProposalDto
  planDecision?: MafPlanDecisionDto
}

/** 落库的 trace 步骤（历史会话回放用），与 Maf.Application 的 ChatTraceStep 对应 */
export interface ChatTraceStepDto {
  kind: 'thought' | 'tool'
  content?: string | null
  toolName?: string | null
  args?: unknown
  result?: string | null
  durationMs?: number
  failed?: boolean
}

/**
 * 随一条消息发送的图片。`dataUrl` 是 `data:image/png;base64,...`，
 * 运行时只在内存里把它转成模型的 image content，不落库字节（落库只记 name / mediaType / size）。
 */
export interface ChatAttachmentDto {
  name: string
  /** image/png | image/jpeg | image/webp */
  mediaType: string
  dataUrl: string
  /** 原始字节数，仅用于展示；不从 base64 反推 */
  size: number
}

/** 与 Maf.Application.Boundaries.Conversations.ConversationReadModel 对应 */
export interface ConversationDto {
  id: string
  title: string
  /** 已按「置顶优先、再按 updatedAt 倒序」排好，前端不再重排 */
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
  /** 这条消息带的图片元信息；老数据没有，`dataUrl` 也为空（字节不落库） */
  attachments?: ChatAttachmentDto[] | null
  /** 该轮的 agent trace，老数据没有 */
  steps?: ChatTraceStepDto[] | null
  /** 该轮的模型用量，老数据没有 */
  usage?: ChatUsage | null
  createdAt: string
}

/** 前端上报的工具声明：只有形状，没有实现——实现在持有文件系统的那一端 */
export interface MafToolDeclaration {
  name: string
  description: string
  parameters: Record<string, unknown>
}

/** 模型接入配置。ApiKey 只进运行时内存，读回来的永远是 `hasApiKey` 布尔值 */
export interface MafAiConfigDto {
  endpoint: string
  modelId: string
  hasApiKey: boolean
}

export interface MafAiConfigInput {
  endpoint: string
  apiKey: string
  modelId: string
  /** 单次模型请求超时；缺省用运行时默认值 */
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

export interface MafRuntimeSnapshot {
  ai: MafAiConfigDto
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
  /** 只取某个 agent 的会话；null = 不限。Chat 传 DEFAULT_AGENT_ID，agent 传项目 id */
  agentId?: string | null
  limit?: number
}

export interface MafStartChatRequest {
  conversationId: string
  prompt: string
  /** 这一轮允许模型往返几轮；null 走运行时策略默认值 */
  maxRounds?: number | null
  /** 单轮输入上下文 Token 预算上限；null 或 <=0 表示不限制（默认不限制） */
  maxContextTokens?: number | null
  /** 执行模式：agent（直接读写执行）或 plan（先只读规划 + HITL 人工确认 + 后执行） */
  mode?: MafAgentMode | null
  attachments?: ChatAttachmentDto[]
}

export interface MafChatStreamHandle {
  /** 拉取这一轮事件的句柄；事件用 `nextChatEvent` 逐个取 */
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

export class MafError extends Error {
  readonly code: string

  constructor(error: MafErrorDto) {
    super(error.message)
    this.name = 'MafError'
    this.code = error.code
  }
}

/** 把 IPC 信封还原成值或异常：调用方只写正常路径，错误码仍保留在 `MafError.code` */
export function unwrapMaf<T>(result: MafResult<T>): T {
  if (result.ok) return result.data

  throw new MafError(result.error)
}

export function isMafError(error: unknown): error is MafError {
  return error instanceof MafError
}

/** Chat 侧会话的固定归属；agent 工作区用项目 id，两边列表才不会互相串 */
export const DEFAULT_AGENT_ID = 'maf-assistant'

/** 进程内原生模块的统一入口：模块 id + 方法名 + JSON 载荷，宿主不解释内容 */
export const NATIVE_CHANNELS = {
  invoke: 'agent:native:invoke',
} as const

export const CHAT_MODULE_ID = 'remote-chat'
export const AGENT_MODULE_ID = 'remote-agent'
export const DESIGN_MODULE_ID = 'remote-design'
export const MAF_MODULE_ID = CHAT_MODULE_ID

/**
 * 渲染进程可用的 maf 通道。
 *
 * 全部是扁平函数（`contextBridge` 只代理函数与可序列化值），
 * 没有 `connectionId` 参数：宿主按 `event.sender.id` 自己算，
 * 一个窗口一份工具声明，Chat 与 Agent 的声明互不串味。
 */
export interface MafBridge {
  /** 当前宿主是否真的挂了运行时（web 端为 false，所有调用回 maf_unavailable） */
  readonly isAvailable: boolean
  listConversations(options?: MafConversationListOptions): Promise<MafResult<ConversationDto[]>>
  getMessages(conversationId: string, limit?: number): Promise<MafResult<ConversationMessageDto[]>>
  createConversation(
    title: string,
    agentId?: string | null
  ): Promise<MafResult<ConversationDto>>
  renameConversation(
    conversationId: string,
    title: string
  ): Promise<MafResult<{ conversationId: string; title: string }>>
  setConversationPinned(
    conversationId: string,
    pinned: boolean
  ): Promise<MafResult<{ conversationId: string; isPinned: boolean }>>
  deleteConversation(conversationId: string): Promise<MafResult<null>>
  /** 起一轮对话；拿到句柄后逐条 `nextChatEvent`，取到 null 表示结束 */
  startChat(request: MafStartChatRequest): Promise<MafResult<MafChatStreamHandle>>
  /** 取下一个事件；阻塞到有事件为止，流结束返回 null */
  nextChatEvent(streamId: string): Promise<MafResult<ChatStreamEvent | null>>
  cancelChat(streamId: string): void
  /** 整表替换本窗口上报给某个 agent 的客户端工具 */
  registerClientTools(
    agentId: string | null,
    declarations: readonly MafToolDeclaration[]
  ): Promise<MafResult<{ count: number }>>
  /** 回填一次工具执行结果；`accepted=false` 表示这一轮已经不认这个 callId */
  submitToolResult(
    callId: string,
    result: string,
    failed: boolean,
    attachments?: readonly ChatAttachmentDto[]
  ): Promise<MafResult<{ accepted: boolean }>>
  /** 提交 Plan 模式 Human-in-the-Loop 审批结果（支持选择预设项及附加自定义说明） */
  submitPlanDecision(input: MafPlanDecisionInput): Promise<MafResult<{ accepted: boolean }>>
  configureAi(input: MafAiConfigInput): Promise<MafResult<MafAiConfigDto>>
  currentSnapshot(): Promise<MafResult<MafRuntimeSnapshot>>
  configureSearch(input: MafSearchConfigInput): Promise<MafResult<MafSearchConfigDto>>
  listMcpServers(): Promise<MafResult<MafMcpServerDto[]>>
  upsertMcpServer(input: MafMcpServerInput): Promise<MafResult<MafMcpServerDto>>
  setMcpServerEnabled(id: string, enabled: boolean): Promise<MafResult<MafMcpServerDto>>
  removeMcpServer(id: string): Promise<MafResult<{ removed: boolean }>>
}

/**
 * 一个原生模块调用的最小传输面：方法名 + JSON 载荷，返回值也是 JSON 字符串。
 * preload 把它接到 IPC 上，测试可以直接给一个假函数。
 */
export type NativeInvoke = (method: string, payloadJson: string) => Promise<string>

/**
 * 把运行时的 JSON 信封适配成 `MafResult`：错误只走返回值，
 * 调用方拿不到 reject，也就不会因为在 UI 层拼错误信息而丢掉 code。
 */
export function createMafBridge(invoke: NativeInvoke): MafBridge {
  async function call<T>(method: string, payload: unknown): Promise<MafResult<T>> {
    try {
      const raw = await invoke(method, JSON.stringify(payload ?? {}))
      const envelope = JSON.parse(raw) as { ok?: boolean; value?: T; error?: MafErrorDto }

      return envelope.ok === true
        ? { ok: true, data: envelope.value as T }
        : { ok: false, error: envelope.error ?? { code: 'unknown', message: '运行时没有返回错误详情' } }
    } catch (error) {
      return {
        ok: false,
        error: {
          code: 'maf_unavailable',
          message: error instanceof Error ? error.message : String(error),
        },
      }
    }
  }

  return {
    isAvailable: true,
    listConversations: (options) =>
      call<ConversationDto[]>('Conversations.list', {
        agentId: options?.agentId ?? null,
        limit: options?.limit ?? null,
      }),
    getMessages: (conversationId, limit) =>
      call<ConversationMessageDto[]>('Conversations.getMessages', { conversationId, limit: limit ?? null }),
    async createConversation(title, agentId) {
      const created = await call<{
        conversationId: string
        title: string
        agentId: string
        modelId: string
        status: number
        lastSequence: number
        createdAt: string
        updatedAt: string
      }>('Conversations.create', { title, agentId: agentId ?? null })

      if (!created.ok) return created

      // 运行时只回「落库那一刻才知道的字段」，其余按新建的默认值补齐，
      // 前端拿到的形状与列表完全一致，不用为刚建的那条写第二套类型
      const value = created.data
      return {
        ok: true,
        data: {
          id: value.conversationId,
          title: value.title,
          isPinned: false,
          agentId: value.agentId,
          userId: null,
          tenantId: null,
          modelId: value.modelId,
          lastSequence: value.lastSequence,
          status: value.status,
          createdAt: value.createdAt,
          updatedAt: value.updatedAt,
        },
      }
    },
    renameConversation: (conversationId, title) =>
      call<{ conversationId: string; title: string }>('Conversations.rename', { conversationId, title }),
    setConversationPinned: (conversationId, pinned) =>
      call<{ conversationId: string; isPinned: boolean }>('Conversations.setPinned', {
        conversationId,
        pinned,
      }),
    async deleteConversation(conversationId) {
      const removed = await call<{ conversationId: string }>('Conversations.remove', { conversationId })
      return removed.ok ? { ok: true, data: null } : removed
    },
    startChat: (request) =>
      call<MafChatStreamHandle>('Chat.start', {
        conversationId: request.conversationId,
        prompt: request.prompt,
        maxRounds: request.maxRounds ?? null,
        maxContextTokens: request.maxContextTokens ?? null,
        mode: request.mode ?? null,
        attachments: request.attachments ?? [],
      }),
    nextChatEvent: (streamId) => call<ChatStreamEvent | null>('Chat.next', { streamId }),
    cancelChat: (streamId) => {
      void call<{ cancelled: boolean }>('Chat.cancel', { streamId })
    },
    registerClientTools: (agentId, declarations) =>
      call<{ count: number }>('Chat.registerTools', { agentId, declarations }),
    submitToolResult: (callId, result, failed, attachments) =>
      call<{ accepted: boolean }>('Chat.submitToolResult', {
        callId,
        result,
        failed,
        attachments: attachments ?? [],
      }),
    submitPlanDecision: (input) =>
      call<{ accepted: boolean }>('Chat.submitPlanDecision', {
        requestId: input.requestId,
        approved: input.approved,
        selectedOptionId: input.selectedOptionId ?? null,
        selectedOptionLabel: input.selectedOptionLabel ?? null,
        customInput: input.customInput ?? null,
      }),
    configureAi: (input) => call<MafAiConfigDto>('Settings.configureAi', input),
    currentSnapshot: () => call<MafRuntimeSnapshot>('Settings.snapshot', {}),
    configureSearch: (input) => call<MafSearchConfigDto>('Settings.configureSearch', input),
    listMcpServers: () => call<MafMcpServerDto[]>('Mcp.list', {}),
    upsertMcpServer: (input) => call<MafMcpServerDto>('Mcp.upsert', input),
    setMcpServerEnabled: (id, enabled) =>
      call<MafMcpServerDto>('Mcp.setEnabled', { id, enabled }),
    removeMcpServer: (id) => call<{ removed: boolean }>('Mcp.remove', { id }),
  }
}

const UNAVAILABLE: MafErrorDto = {
  code: 'maf_unavailable',
  message: '当前宿主没有 Agent 运行时：对话能力只在桌面端可用。',
}

/**
 * 没有运行时的宿主（web / standalone dev）用的空实现。
 * 返回失败信封而不是抛异常，微应用只需要一条错误处理路径。
 */
export function createUnavailableMafBridge(reason: MafErrorDto = UNAVAILABLE): MafBridge {
  const fail = <T>(): Promise<MafResult<T>> => Promise.resolve({ ok: false, error: reason })

  return {
    isAvailable: false,
    listConversations: fail,
    getMessages: fail,
    createConversation: fail,
    renameConversation: fail,
    setConversationPinned: fail,
    deleteConversation: () => fail<null>(),
    startChat: fail,
    nextChatEvent: () => fail<null>(),
    cancelChat: () => undefined,
    registerClientTools: fail,
    submitToolResult: fail,
    submitPlanDecision: fail,
    configureAi: fail,
    currentSnapshot: fail,
    configureSearch: fail,
    listMcpServers: fail,
    upsertMcpServer: fail,
    setMcpServerEnabled: fail,
    removeMcpServer: fail,
  }
}
