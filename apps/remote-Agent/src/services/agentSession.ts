import {
  createConversation,
  createConversationConnection,
  fetchConversations,
  fetchMessages,
  registerClientTools,
  startHubConnection,
  type ConversationDto,
  type ConversationMessageDto,
  type HubConnection,
} from '@agent/api-client'
import { createFileSystemTools, type AgentTool } from '@agent/fs/tools'

/**
 * 写工具已经放开：文件树、编辑器、agent 共用同一个项目根，模型写进去用户当场能看见，
 * 而且每次改动都会在 trace 里带 diff。清单本身是单一来源——后端不认识这些工具，全靠上报。
 */
const tools: AgentTool[] = createFileSystemTools('readwrite')

/** 会话列表标题取首句，别让一条 4000 字的提示词变成列表标题 */
const TITLE_MAX = 30

let connectionPromise: Promise<HubConnection> | undefined
let projectId: string | undefined
let conversationId: string | undefined

export function connect(): Promise<HubConnection> {
  connectionPromise ??= open()
  return connectionPromise
}

export function getTool(name: string): AgentTool | undefined {
  return tools.find((tool) => tool.definition.name === name)
}

/**
 * 项目是会话的归属（后端 AgentId）：换项目等于换一份会话列表，
 * 当前会话必须一起丢掉，否则新项目的消息会写进上一个项目的会话。
 */
export function setProject(id: string | undefined): void {
  if (id === projectId) return

  projectId = id
  conversationId = undefined

  // 归属变了，已建立的连接要重报一遍，否则服务端还挂着上一个项目的工具声明
  void connectionPromise?.then((connection) => syncTools(connection)).catch(() => undefined)
}

export function getConversationId(): string | undefined {
  return conversationId
}

export async function listConversations(): Promise<ConversationDto[]> {
  if (!projectId) return []

  const connection = await connect()
  return fetchConversations(connection, { agentId: projectId })
}

/** 打开历史会话：先取消息再切 id，拉取失败时仍停在原来那条上 */
export async function openConversation(id: string): Promise<ConversationMessageDto[]> {
  const connection = await connect()
  const messages = await fetchMessages(connection, id)

  conversationId = id
  return messages
}

/** 会话按需创建：第一次发消息才建，避免打开面板就多出一条空会话 */
export async function ensureConversation(prompt: string): Promise<string> {
  if (conversationId) return conversationId
  if (!projectId) throw new Error('没有打开的 agent 项目')

  const connection = await connect()
  conversationId = await createConversation(connection, titleOf(prompt), projectId)

  return conversationId
}

export function resetConversation(): void {
  conversationId = undefined
}

function titleOf(prompt: string): string {
  const line = prompt.trim().split('\n')[0]?.trim() ?? ''

  return line.length > TITLE_MAX ? `${line.slice(0, TITLE_MAX)}…` : line || 'Agent 工作区'
}

async function open(): Promise<HubConnection> {
  const connection = createConversationConnection()

  try {
    await startHubConnection(connection)

    // 重连后 ConnectionId 换了，服务端按连接存的那份声明已经随旧连接销毁，必须重报
    connection.onreconnected(() => {
      void syncTools(connection).catch(() => undefined)
    })

    // 自动重连放弃后才走到这里；留着旧 promise 会让后续每次调用都拿到一条停掉的连接
    connection.onclose(() => {
      connectionPromise = undefined
    })

    await syncTools(connection)
    return connection
  } catch (error) {
    // 失败的 promise 留在缓存里会让之后每次调用都立刻失败，清掉才能重试
    connectionPromise = undefined
    throw error
  }
}

function syncTools(connection: HubConnection): Promise<void> {
  // 没有打开的项目就不上报：服务端拿不到归属，会整表丢弃，模型也就看不到这些工具
  if (!projectId) return Promise.resolve()

  return registerClientTools(
    connection,
    projectId,
    tools.map((tool) => tool.definition)
  )
}
