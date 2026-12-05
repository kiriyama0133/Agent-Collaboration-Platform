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
import {
  clampAgentLimits,
  DEFAULT_AGENT_LIMITS,
  DEFAULT_SHELL_LIMITS,
  hasDesktopBridge,
  type AgentLimits,
  type ShellLimits,
} from '@agent/platform'
import {
  adaptSdkPluginToToolProvider,
  createStaticToolProvider,
  MICRO_APP_IDS,
  toolRegistry,
  type AgentTool,
} from '@agent/tools'
import { snapdomPlugin } from '@agent/tool-snapdom'
import { useAgentTerminalStore } from '../stores/agentTerminalStore'
import { createShellTools, type TerminalRecorder } from './shellTools'

/** 会话列表标题取首句，别让一条 4000 字的提示词变成列表标题 */
const TITLE_MAX = 30

let connectionPromise: Promise<HubConnection> | undefined
let projectId: string | undefined
let conversationId: string | undefined
let suppressRegistrySync = false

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
 * 注册内置工具提供者：
 * - screenshot：DOM 截图，web 与桌面均可用
 * - shell：仅桌面桥提供 `shell` 时注册，web 端不暴露不存在的能力
 *
 * 文件系统工具（fs / fs-node）已抽离为独立插件，通过 remote-Tools 安装后经 `toolRegistry` 动态热装载，
 * 下方的 `onChange` 订阅会自动把最新工具清单同步给后端。
 */
function registerBuiltinProviders(limits: ShellLimits = shellLimits): void {
  suppressRegistrySync = true
  try {
    toolRegistry.register(
      adaptSdkPluginToToolProvider(snapdomPlugin, {
        providerId: 'screenshot',
        appIds: [MICRO_APP_IDS.agent],
        getRootElement: () => document.querySelector('[data-agent-root]'),
      })
    )

    const shell = hasDesktopBridge() ? window.agentBridge?.shell : undefined
    if (shell) {
      toolRegistry.register(
        createStaticToolProvider(
          'shell',
          createShellTools(shell, () => projectId, limits, terminal),
          { appIds: [MICRO_APP_IDS.agent], platforms: ['desktop'] }
        )
      )
    } else {
      toolRegistry.unregister('shell')
    }
  } finally {
    suppressRegistrySync = false
  }
}

registerBuiltinProviders()

// 外部 provider 增删改工具时，若连接已建立且有激活项目，立刻把最新声明同步给后端
toolRegistry.onChange(() => {
  if (suppressRegistrySync || !projectId || !connectionPromise) return
  void connectionPromise
    .then((connection) =>
      registerClientTools(connection, projectId!, toolRegistry.getDefinitions(MICRO_APP_IDS.agent))
    )
    .catch(() => undefined)
})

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
  registerBuiltinProviders(shellLimits)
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
  return toolRegistry.get(name, MICRO_APP_IDS.agent)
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

  return registerClientTools(connection, projectId, toolRegistry.getDefinitions(MICRO_APP_IDS.agent))
}
