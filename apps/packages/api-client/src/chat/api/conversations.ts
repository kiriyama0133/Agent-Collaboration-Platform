import type { HubConnection, IStreamResult } from '@microsoft/signalr'
import { apiConfig } from '../../config'
import { buildHubConnection } from '../../signalr/hub'
import type { ChatStreamEvent } from '../model/chatStreamEvent'
import type { ConversationDto, ConversationMessageDto } from '../model/conversation'

/** 与 MafService.WebApi.Hubs.ConversationHub 的方法名保持一致 */
const HubMethods = {
  getConversations: 'GetConversations',
  getMessages: 'GetMessages',
  createConversation: 'CreateConversation',
  renameConversation: 'RenameConversation',
  deleteConversation: 'DeleteConversation',
  streamChat: 'StreamChat',
} as const

const HubEvents = {
  conversationsChanged: 'ConversationsChanged',
} as const

export function createConversationConnection(): HubConnection {
  return buildHubConnection(`${apiConfig.baseUrl}${apiConfig.conversationHubPath}`)
}

/** SignalR 按参数位置绑定，三个占位参数分别对应 agentId / userId / limit */
export function fetchConversations(
  connection: HubConnection,
  limit = 50
): Promise<ConversationDto[]> {
  return connection.invoke<ConversationDto[]>(HubMethods.getConversations, null, null, limit)
}

export function fetchMessages(
  connection: HubConnection,
  conversationId: string,
  limit = 50
): Promise<ConversationMessageDto[]> {
  return connection.invoke<ConversationMessageDto[]>(HubMethods.getMessages, conversationId, limit)
}

export function createConversation(connection: HubConnection, title: string): Promise<string> {
  return connection.invoke<string>(HubMethods.createConversation, title)
}

export function renameConversation(
  connection: HubConnection,
  conversationId: string,
  title: string
): Promise<string> {
  return connection.invoke<string>(HubMethods.renameConversation, conversationId, title)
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

/** 服务端推的是结构化事件流（thought / message_delta / tool_call ...），不是纯文本 */
export async function* streamChat(
  connection: HubConnection,
  conversationId: string,
  prompt: string
): AsyncGenerator<ChatStreamEvent> {
  const stream = connection.stream<ChatStreamEvent>(HubMethods.streamChat, conversationId, prompt)
  yield* fromStreamResult(stream)
}

async function* fromStreamResult<T>(stream: IStreamResult<T>): AsyncGenerator<T> {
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

  try {
    while (true) {
      if (queue.length === 0) {
        // 消费端必须逐块等待，串行是流式语义本身
        // eslint-disable-next-line no-await-in-loop
        await new Promise<void>((resolve) => {
          wake = resolve
        })
      }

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
    if (!finished) void subscription.dispose()
  }
}
