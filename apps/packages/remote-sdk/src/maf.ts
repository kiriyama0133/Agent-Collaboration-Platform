import {
  unwrapMaf,
  type ChatAttachmentDto,
  type ChatStreamEvent,
  type ConversationDto,
  type ConversationMessageDto,
  type MafAiConfigDto,
  type MafAiConfigInput,
  type MafBridge,
  type MafConversationListOptions,
  type MafMcpServerDto,
  type MafMcpServerInput,
  type MafRuntimeSnapshot,
  type MafSearchConfigDto,
  type MafSearchConfigInput,
  type MafStartChatRequest,
  type MafToolDeclaration,
} from '@agent/platform'

/**
 * 微应用侧的对话客户端：把运行时的扁平调用（`startChat` + `nextChatEvent`）组合成
 * 微应用惯用的形状——`streamChat` 是 async generator，错误是 `MafError`。
 *
 * 只做组合，不做业务：谁该发什么、什么时候刷新列表，仍然属于各应用自己。
 */
export interface MafClient {
  readonly bridge: MafBridge
  /** 调用本微应用专属 Native RPC 方法，自动解包 MafResult */
  invoke<T = unknown>(method: string, payload?: unknown): Promise<T>
  listConversations(options?: MafConversationListOptions): Promise<ConversationDto[]>
  getMessages(conversationId: string, limit?: number): Promise<ConversationMessageDto[]>
  createConversation(title: string, agentId?: string | null): Promise<ConversationDto>
  renameConversation(
    conversationId: string,
    title: string
  ): Promise<{ conversationId: string; title: string }>
  setConversationPinned(
    conversationId: string,
    pinned: boolean
  ): Promise<{ conversationId: string; isPinned: boolean }>
  deleteConversation(conversationId: string): Promise<void>
  /**
   * 跑一轮对话并逐个 yield 事件。`conversations_changed` 不进流，转成
   * `onConversationsChanged` 的广播——它不是对话内容，渲染层不该看见它。
   */
  streamChat(request: MafStartChatRequest, signal?: AbortSignal): AsyncGenerator<ChatStreamEvent>
  onConversationsChanged(handler: () => void): () => void
  registerClientTools(agentId: string | null, declarations: readonly MafToolDeclaration[]): Promise<void>
  submitToolResult(
    callId: string,
    result: string,
    failed?: boolean,
    attachments?: readonly ChatAttachmentDto[]
  ): Promise<boolean>
  configureAi(input: MafAiConfigInput): Promise<MafAiConfigDto>
  snapshot(): Promise<MafRuntimeSnapshot>
  configureSearch(input: MafSearchConfigInput): Promise<MafSearchConfigDto>
  listMcpServers(): Promise<MafMcpServerDto[]>
  upsertMcpServer(input: MafMcpServerInput): Promise<MafMcpServerDto>
  setMcpServerEnabled(id: string, enabled: boolean): Promise<MafMcpServerDto>
  removeMcpServer(id: string): Promise<boolean>
}

export function createMafClient(bridge: MafBridge): MafClient {
  const conversationsChanged = new Set<() => void>()

  function emitConversationsChanged(): void {
    for (const handler of conversationsChanged) handler()
  }

  async function* streamChat(
    request: MafStartChatRequest,
    signal?: AbortSignal
  ): AsyncGenerator<ChatStreamEvent> {
    if (signal?.aborted) return

    const handle = unwrapMaf(await bridge.startChat(request))

    // 取消只是让运行时停下，流的收尾仍统一走那条 null
    const onAbort = () => bridge.cancelChat(handle.streamId)
    signal?.addEventListener('abort', onAbort, { once: true })

    try {
      while (true) {
        if (signal?.aborted) return

        // 逐条拉取，await 本身就是流式语义
        // eslint-disable-next-line no-await-in-loop
        const event = unwrapMaf(await bridge.nextChatEvent(handle.streamId))

        if (event === null) return

        // 会话列表变了不是对话内容，转成广播，渲染层不该看见它
        if (event.event === 'conversations_changed') {
          emitConversationsChanged()
          continue
        }

        yield event
      }
    } finally {
      signal?.removeEventListener('abort', onAbort)
      // 中途 return / throw 时没人再拉这一轮，必须让运行时停下，否则模型会一直跑下去
      bridge.cancelChat(handle.streamId)
    }
  }

  return {
    bridge,
    invoke: async <T = unknown>(method: string, payload?: unknown) =>
      unwrapMaf(await bridge.invoke<T>(method, payload)),
    listConversations: async (options) => unwrapMaf(await bridge.listConversations(options)),
    getMessages: async (conversationId, limit) =>
      unwrapMaf(await bridge.getMessages(conversationId, limit)),
    createConversation: async (title, agentId) =>
      unwrapMaf(await bridge.createConversation(title, agentId)),
    renameConversation: async (conversationId, title) =>
      unwrapMaf(await bridge.renameConversation(conversationId, title)),
    setConversationPinned: async (conversationId, pinned) =>
      unwrapMaf(await bridge.setConversationPinned(conversationId, pinned)),
    async deleteConversation(conversationId) {
      unwrapMaf(await bridge.deleteConversation(conversationId))
    },
    streamChat,
    onConversationsChanged(handler) {
      conversationsChanged.add(handler)
      return () => {
        conversationsChanged.delete(handler)
      }
    },
    async registerClientTools(agentId, declarations) {
      unwrapMaf(await bridge.registerClientTools(agentId, declarations))
    },
    submitToolResult: async (callId, result, failed = false, attachments = []) =>
      unwrapMaf(await bridge.submitToolResult(callId, result, failed, attachments)).accepted,
    configureAi: async (input) => unwrapMaf(await bridge.configureAi(input)),
    snapshot: async () => unwrapMaf(await bridge.currentSnapshot()),
    configureSearch: async (input) => unwrapMaf(await bridge.configureSearch(input)),
    listMcpServers: async () => unwrapMaf(await bridge.listMcpServers()),
    upsertMcpServer: async (input) => unwrapMaf(await bridge.upsertMcpServer(input)),
    setMcpServerEnabled: async (id, enabled) =>
      unwrapMaf(await bridge.setMcpServerEnabled(id, enabled)),
    removeMcpServer: async (id) => unwrapMaf(await bridge.removeMcpServer(id)).removed,
  }
}
