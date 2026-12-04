import type { HubConnection, IStreamResult } from '@microsoft/signalr'
import { apiConfig } from '../../config'
import { buildHubConnection } from '../../signalr/hub'
import type { ChatAttachmentDto } from '../model/attachment'
import type { ChatStreamEvent } from '../model/chatStreamEvent'
import type { ConversationDto, ConversationMessageDto } from '../model/conversation'

/** 与 MafService.WebApi.Hubs.ConversationHub 的方法名保持一致 */
const HubMethods = {
  getConversations: 'GetConversations',
  getMessages: 'GetMessages',
  createConversation: 'CreateConversation',
  renameConversation: 'RenameConversation',
  setConversationPinned: 'SetConversationPinned',
  deleteConversation: 'DeleteConversation',
  streamChat: 'StreamChat',
  registerClientTools: 'RegisterClientTools',
  submitToolResult: 'SubmitToolResult',
  getMcpPlugins: 'GetMcpPlugins',
} as const

const HubEvents = {
  conversationsChanged: 'ConversationsChanged',
} as const

export function createConversationConnection(): HubConnection {
  return buildHubConnection(`${apiConfig.baseUrl}${apiConfig.conversationHubPath}`)
}

/**
 * 后端 CreateConversationInput 的默认 AgentId。
 * Chat 侧的会话都归它，agent 工作区用项目 id，两边列表才不会互相串。
 */
export const DEFAULT_AGENT_ID = 'maf-assistant'

export interface FetchConversationsOptions {
  /** 只取某个 agent 的会话；null = 不限（后端参数按位置传，不能省略） */
  agentId?: string | null
  limit?: number
}

/** SignalR 按参数位置绑定，三个实参分别对应 agentId / userId / limit */
export function fetchConversations(
  connection: HubConnection,
  options: FetchConversationsOptions = {}
): Promise<ConversationDto[]> {
  const { agentId = null, limit = 50 } = options

  return connection.invoke<ConversationDto[]>(HubMethods.getConversations, agentId, null, limit)
}

export function fetchMessages(
  connection: HubConnection,
  conversationId: string,
  limit = 50
): Promise<ConversationMessageDto[]> {
  return connection.invoke<ConversationMessageDto[]>(HubMethods.getMessages, conversationId, limit)
}

/** agentId 是会话归属：agent 工作区传项目 id，Chat 传 null 走默认 agent */
export function createConversation(
  connection: HubConnection,
  title: string,
  agentId: string | null = null
): Promise<string> {
  return connection.invoke<string>(HubMethods.createConversation, title, agentId)
}

export function renameConversation(
  connection: HubConnection,
  conversationId: string,
  title: string
): Promise<string> {
  return connection.invoke<string>(HubMethods.renameConversation, conversationId, title)
}

/** 返回落库后的状态，前端用它回填而不是自己猜 */
export function setConversationPinned(
  connection: HubConnection,
  conversationId: string,
  pinned: boolean
): Promise<boolean> {
  return connection.invoke<boolean>(HubMethods.setConversationPinned, conversationId, pinned)
}

export function deleteConversation(
  connection: HubConnection,
  conversationId: string
): Promise<boolean> {
  return connection.invoke<boolean>(HubMethods.deleteConversation, conversationId)
}

/** 服务端落库后广播，前端据此刷新列表（标题、排序都会变） */
export function onConversationsChanged(
  connection: HubConnection,
  handler: () => void
): () => void {
  connection.on(HubEvents.conversationsChanged, handler)
  return () => connection.off(HubEvents.conversationsChanged, handler)
}

/** 前端上报的工具声明：只有形状，没有实现——实现在持有文件系统的那一端 */
export interface ClientToolDeclarationDto {
  name: string
  description: string
  parameters: Record<string, unknown>
}

/**
 * 连接建立后同步本端可用的工具，整表替换。
 * 重连必须重报一次，否则断线重连之后模型那边就看不到这些工具了。
 * agentId 是工具归属：服务端只把与会话 AgentId 相同的声明交给模型，Chat 不注册也就拿不到。
 */
export function registerClientTools(
  connection: HubConnection,
  agentId: string,
  declarations: readonly ClientToolDeclarationDto[]
): Promise<void> {
  return connection.invoke<void>(HubMethods.registerClientTools, agentId, declarations)
}

/**
 * 回填一次前端工具的执行结果。callId 必须用流里 tool_call 事件给的那个，
 * 换一个后端就配不上对，下一轮会直接 400。
 * `attachments` 是工具产出的图片（截图）：工具结果本身只有文本，图片由后端补成一条
 * 带 image content 的用户消息，模型才真的看得见。
 * 返回 false 表示服务端已经不认这次调用（重连换了连接、turn 被取消或超时），结果被丢弃。
 */
export function submitToolResult(
  connection: HubConnection,
  callId: string,
  result: string,
  failed = false,
  attachments: readonly ChatAttachmentDto[] = []
): Promise<boolean> {
  return connection.invoke<boolean>(HubMethods.submitToolResult, callId, result, failed, attachments)
}

/** 随本轮请求透传给后端的临时 MCP 配置（不落库） */
export interface McpServerConfigWireDto {
  name: string
  transportType: string
  endpointOrCommand: string
  configValues?: Record<string, string>
}

export interface McpPluginConfigFieldDto {
  key: string
  label: string
  required: boolean
  secret: boolean
  placeholder?: string | null
  defaultValue?: string | null
}

export interface McpPluginDescriptorDto {
  id: string
  displayName: string
  description: string
  supportedTransports: string[]
  defaultEndpoint?: string | null
  configFields: McpPluginConfigFieldDto[]
}

/** 读取后端启动时从 plugins/mcp/*.dll 动态加载的 MCP 插件清单 */
export function fetchMcpPlugins(connection: HubConnection): Promise<McpPluginDescriptorDto[]> {
  return connection.invoke<McpPluginDescriptorDto[]>(HubMethods.getMcpPlugins)
}

/**
 * 服务端推的是结构化事件流（thought / message_delta / tool_call ...），不是纯文本。
 * `maxRounds` 是这一轮允许模型往返几轮：由前端按本机设置给，服务端会再夹一次。
 * `attachments` 是随这条提问一起发的图片（粘贴 / 截图）。
 * `mcpConfigs` 是随本轮请求透传的临时 MCP 配置（不落库）。
 * 不用 undefined 省略——SignalR 的实参个数必须与 hub 方法一一对应，缺一个就调不通。
 */
export async function* streamChat(
  connection: HubConnection,
  conversationId: string,
  prompt: string,
  maxRounds: number | null = null,
  attachments: readonly ChatAttachmentDto[] = [],
  mcpConfigs: readonly McpServerConfigWireDto[] = [],
  signal?: AbortSignal
): AsyncGenerator<ChatStreamEvent> {
  if (signal?.aborted) return
  const stream = connection.stream<ChatStreamEvent>(
    HubMethods.streamChat,
    conversationId,
    prompt,
    maxRounds,
    attachments,
    mcpConfigs
  )
  yield* fromStreamResult(stream, signal)
}

async function* fromStreamResult<T>(stream: IStreamResult<T>, signal?: AbortSignal): AsyncGenerator<T> {
  const queue: Array<{ value?: T; error?: unknown; done?: boolean }> = []
  let wake: (() => void) | undefined
  let finished = false

  const enqueue = (item: { value?: T; error?: unknown; done?: boolean }) => {
    queue.push(item)
    wake?.()
    wake = undefined
  }

  const subscription = stream.subscribe({
    next: (value) => enqueue({ value }),
    error: (error) => enqueue({ error }),
    complete: () => enqueue({ done: true }),
  })

  const onAbort = () => {
    void subscription.dispose()
    enqueue({ done: true })
  }
  signal?.addEventListener('abort', onAbort, { once: true })

  try {
    while (true) {
      if (signal?.aborted) return

      if (queue.length === 0) {
        // 消费端必须逐块等待，串行是流式语义本身
        // eslint-disable-next-line no-await-in-loop
        await new Promise<void>((resolve) => {
          wake = resolve
        })
      }

      if (signal?.aborted) return

      const item = queue.shift()
      if (!item) continue

      if (item.done) {
        finished = true
        return
      }

      if (item.error) throw item.error

      yield item.value as T
    }
  } finally {
    signal?.removeEventListener('abort', onAbort)
    if (!finished) void subscription.dispose()
  }
}
