import type {
  ChatStreamEvent,
  ConversationDto,
  ConversationMessageDto,
  MafAiConfigDto,
  MafChatStreamHandle,
  MafErrorDto,
  MafMcpServerDto,
  MafResult,
  MafRuntimeSnapshot,
  MafSearchConfigDto,
} from '../contracts/maf'
import type { MafBridge, NativeInvoke } from '../interfaces/maf'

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
        : {
            ok: false,
            error: envelope.error ?? { code: 'unknown', message: '运行时没有返回错误详情' },
          }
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
    invoke: <T = unknown>(method: string, payload?: unknown) => call<T>(method, payload),
    listConversations: (options) =>
      call<ConversationDto[]>('Conversations.list', {
        agentId: options?.agentId ?? null,
        limit: options?.limit ?? null,
      }),
    getMessages: (conversationId, limit) =>
      call<ConversationMessageDto[]>('Conversations.getMessages', {
        conversationId,
        limit: limit ?? null,
      }),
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
      call<{ conversationId: string; title: string }>('Conversations.rename', {
        conversationId,
        title,
      }),
    setConversationPinned: (conversationId, pinned) =>
      call<{ conversationId: string; isPinned: boolean }>('Conversations.setPinned', {
        conversationId,
        pinned,
      }),
    async deleteConversation(conversationId) {
      const removed = await call<{ conversationId: string }>('Conversations.remove', {
        conversationId,
      })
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
        contextOptions: request.contextOptions ?? null,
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

/** 没有运行时的宿主（web / standalone dev）用的空实现 */
export function createUnavailableMafBridge(reason: MafErrorDto = UNAVAILABLE): MafBridge {
  const fail = <T>(): Promise<MafResult<T>> => Promise.resolve({ ok: false, error: reason })

  return {
    isAvailable: false,
    invoke: fail,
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
    configureAi: fail,
    currentSnapshot: fail,
    configureSearch: fail,
    listMcpServers: fail,
    upsertMcpServer: fail,
    setMcpServerEnabled: fail,
    removeMcpServer: fail,
  }
}
