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
import {
  clampAgentLimits,
  DEFAULT_AGENT_LIMITS,
  DEFAULT_SHELL_LIMITS,
  hasDesktopBridge,
  type AgentLimits,
  type ShellLimits,
} from '@agent/platform'
import { useAgentTerminalStore } from '../stores/agentTerminalStore'
import { createScreenshotTool } from './screenshotTool'
import { createShellTools, type TerminalRecorder } from './shellTools'

/** 会话列表标题取首句，别让一条 4000 字的提示词变成列表标题 */
const TITLE_MAX = 30

let connectionPromise: Promise<HubConnection> | undefined
let projectId: string | undefined
let conversationId: string | undefined

/** 最近一次从设置里读到的边界；工具声明与每一轮都从这里取 */
let shellLimits: ShellLimits = DEFAULT_SHELL_LIMITS
let agentLimits: AgentLimits = DEFAULT_AGENT_LIMITS

/**
 * 命令的伪终端记录。store 在这里只是被调用，工具本身仍然不认识 UI——
 * 换一个前端（或没有终端）时传别的实现就行。
 */
const terminal: TerminalRecorder = {
  begin: (input) => useAgentTerminalStore().begin(input),
  finish: (id, result) => useAgentTerminalStore().finish(id, result),
  fail: (id, message) => useAgentTerminalStore().fail(id, message),
}

/**
 * 写工具已经放开：文件树、编辑器、agent 共用同一个项目根，模型写进去用户当场能看见，
 * 而且每次改动都会在 trace 里带 diff。清单本身是单一来源——后端不认识这些工具，全靠上报。
 *
 * 命令工具只在桌面桥提供 `shell` 时加入：web 端声明了也执行不了，
 * 不如让模型根本看不到，这也是"退化"最省事的形态。
 */
let tools: AgentTool[] = buildTools()

function buildTools(limits: ShellLimits = shellLimits): AgentTool[] {
  const fileTools = createFileSystemTools('readwrite')
  const shell = hasDesktopBridge() ? window.agentBridge?.shell : undefined

  // 截图永远可用：DOM 只在前端存在，web 和桌面都在同一页里
  const screenshot = createScreenshotTool(() => document.querySelector('[data-agent-root]'))

  return shell
    ? [...fileTools, screenshot, ...createShellTools(shell, () => projectId, limits, terminal)]
    : [...fileTools, screenshot]
}

function settingsBridge() {
  return hasDesktopBridge() ? window.agentBridge?.settings : undefined
}

/** 超时边界进了工具声明，所以连上之前要按设置重建一次，否则模型看到的还是默认值 */
async function refreshSettings(): Promise<void> {
  const settings = settingsBridge()
  if (!settings) return

  const current = await settings.get().catch(() => undefined)
  if (!current) return

  shellLimits = current.shell
  agentLimits = clampAgentLimits(current.agent)
  tools = buildTools()
}

/**
 * 每一轮都现取：设置里改完轮数，下一条消息就该生效，
 * 而不是等下一次重连或切项目。读的是主进程内存里的那份，不查库。
 */
export async function resolveAgentLimits(): Promise<AgentLimits> {
  await refreshSettings()
  return agentLimits
}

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

async function syncTools(connection: HubConnection): Promise<void> {
  // 没有打开的项目就不上报：服务端拿不到归属，会整表丢弃，模型也就看不到这些工具
  if (!projectId) return

  // 声明里带着超时边界，每次上报前按当前设置重建，改完设置切个项目就能生效
  await refreshSettings()

  return registerClientTools(
    connection,
    projectId,
    tools.map((tool) => tool.definition)
  )
}
