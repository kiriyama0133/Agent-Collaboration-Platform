import type {
  ChatAttachmentDto,
  ChatStreamEvent,
  ConversationDto,
  ConversationMessageDto,
  MafAiConfigDto,
  MafAiConfigInput,
  MafChatStreamHandle,
  MafConversationListOptions,
  MafMcpServerDto,
  MafMcpServerInput,
  MafResult,
  MafRuntimeSnapshot,
  MafSearchConfigDto,
  MafSearchConfigInput,
  MafStartChatRequest,
  MafToolDeclaration,
} from '../contracts/maf'

/** 原生模块调用的最小传输面：方法名 + JSON 载荷 → JSON 字符串 */
export type NativeInvoke = (method: string, payloadJson: string) => Promise<string>

/** 渲染进程可用的 MAF 运行时桥接接口 */
export interface MafBridge {
  readonly isAvailable: boolean
  invoke<T = unknown>(method: string, payload?: unknown): Promise<MafResult<T>>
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
  startChat(request: MafStartChatRequest): Promise<MafResult<MafChatStreamHandle>>
  nextChatEvent(streamId: string): Promise<MafResult<ChatStreamEvent | null>>
  cancelChat(streamId: string): void
  registerClientTools(
    agentId: string | null,
    declarations: readonly MafToolDeclaration[]
  ): Promise<MafResult<{ count: number }>>
  submitToolResult(
    callId: string,
    result: string,
    failed: boolean,
    attachments?: readonly ChatAttachmentDto[]
  ): Promise<MafResult<{ accepted: boolean }>>
  configureAi(input: MafAiConfigInput): Promise<MafResult<MafAiConfigDto>>
  currentSnapshot(): Promise<MafResult<MafRuntimeSnapshot>>
  configureSearch(input: MafSearchConfigInput): Promise<MafResult<MafSearchConfigDto>>
  listMcpServers(): Promise<MafResult<MafMcpServerDto[]>>
  upsertMcpServer(input: MafMcpServerInput): Promise<MafResult<MafMcpServerDto>>
  setMcpServerEnabled(id: string, enabled: boolean): Promise<MafResult<MafMcpServerDto>>
  removeMcpServer(id: string): Promise<MafResult<{ removed: boolean }>>
}
