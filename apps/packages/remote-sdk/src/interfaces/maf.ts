import type {
  ChatAttachmentDto,
  ChatStreamEvent,
  ConversationDto,
  ConversationMessageDto,
  MafAiConfigDto,
  MafAiConfigInput,
  MafBridge,
  MafConversationListOptions,
  MafMcpServerDto,
  MafMcpServerInput,
  MafRuntimeSnapshot,
  MafSearchConfigDto,
  MafSearchConfigInput,
  MafStartChatRequest,
  MafToolDeclaration,
} from '@agent/platform'

/** 微应用侧的对话客户端接口 */
export interface MafClient {
  readonly bridge: MafBridge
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
  streamChat(request: MafStartChatRequest, signal?: AbortSignal): AsyncGenerator<ChatStreamEvent>
  onConversationsChanged(handler: () => void): () => void
  registerClientTools(
    agentId: string | null,
    declarations: readonly MafToolDeclaration[]
  ): Promise<void>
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
