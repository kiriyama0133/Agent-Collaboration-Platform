import {
  createConversation,
  createConversationConnection,
  fetchConversations,
  fetchMessages,
  HubConnectionTimeoutError,
  parseServerError,
  registerClientTools,
  startHubConnection,
  streamChat,
  submitToolResult,
  type ChatStreamEvent,
  type ConversationDto,
  type ConversationMessageDto,
  type HubConnection,
} from '@agent/api-client'
import {
  clampAgentLimits,
  DEFAULT_AGENT_LIMITS,
  hasDesktopBridge,
  type AppSettings,
} from '@agent/platform'
import { MICRO_APP_IDS, toOutcome, toolRegistry, type AgentImage } from '@agent/tools'
import openPencilDesignSkill from '../../../../tools/openpencil-plugin/skills/openpencil-design/SKILL.md?raw'
import { resetStyleGuideSession, setStyleGuideSession } from './designStyleGuides'
import { ensureOpenPencilToolsRegistered } from './designTools'

const NETWORK_ERROR_PATTERN =
  /failed to complete negotiation|failed to fetch|networkerror|err_connection|econnrefused|load failed|connection closed|unable to connect|websocket/i

async function resolveMaxRounds(): Promise<number> {
  const settingsBridge = hasDesktopBridge()
    ? (window as { agentBridge?: { settings?: { get(): Promise<AppSettings> } } }).agentBridge?.settings
    : undefined
  if (!settingsBridge) return DEFAULT_AGENT_LIMITS.maxRounds

  const current = await settingsBridge.get().catch(() => undefined)
  return current ? clampAgentLimits(current.agent).maxRounds : DEFAULT_AGENT_LIMITS.maxRounds
}

let connectionPromise: Promise<HubConnection> | undefined

async function connect(): Promise<HubConnection> {
  ensureOpenPencilToolsRegistered()
  if (connectionPromise) return connectionPromise

  const pending = (async () => {
    const connection = createConversationConnection()
    await startHubConnection(connection)
    return connection
  })()

  connectionPromise = pending
  try {
    return await pending
  } catch (error) {
    connectionPromise = undefined
    throw error
  }
}

export function describeDesignAgentError(error: unknown): string {
  if (error instanceof HubConnectionTimeoutError) {
    return '连接 MafService 超时，请确认后端已启动后重试'
  }
  const { message } = parseServerError(error)
  if (message && NETWORK_ERROR_PATTERN.test(message)) {
    return '无法连接到后端服务，请确认 MafService 已启动并检查网络后重试'
  }
  return message || (error instanceof Error ? error.message : 'Agent 执行失败')
}

export interface DesignAgentHandlers {
  thoughtStart(text: string): void
  thoughtDelta(text: string): void
  toolStart(callId: string, name: string, args: Record<string, unknown>): void
  toolResult(callId: string, result: string, failed: boolean, images?: AgentImage[]): void
  delta(text: string): void
}

export function designAgentIdOf(canvasId: string): string {
  return `openpencil:${canvasId}`
}

export async function listDesignConversations(canvasId: string): Promise<ConversationDto[]> {
  const connection = await connect()
  return fetchConversations(connection, { agentId: designAgentIdOf(canvasId) })
}

export async function loadDesignConversationMessages(
  conversationId: string
): Promise<ConversationMessageDto[]> {
  const connection = await connect()
  return fetchMessages(connection, conversationId)
}

export async function runDesignAgentTurn(
  canvasId: string,
  canvasName: string,
  conversationId: string | null,
  prompt: string,
  handlers: DesignAgentHandlers,
  signal?: AbortSignal
): Promise<string> {
  const agentId = designAgentIdOf(canvasId)
  const connection = await connect()
  if (signal?.aborted) return conversationId ?? ''

  // 仅上报声明允许注入到 remote-design 的工具，严禁将 remote-agent 的 fs/shell 等工具泄漏给画布会话
  await registerClientTools(connection, agentId, toolRegistry.getDefinitions(MICRO_APP_IDS.design))
  if (signal?.aborted) return conversationId ?? ''

  const isFirstTurn = !conversationId
  const activeConversationId =
    conversationId ??
    (await createConversation(connection, prompt.slice(0, 30) || canvasName, agentId))
  if (signal?.aborted) return activeConversationId

  // 按会话维度隔离风格指南去重缓存：同一会话重复拉取同一 styleKey 不会重复膨胀上下文
  setStyleGuideSession(activeConversationId)
  if (isFirstTurn) resetStyleGuideSession(activeConversationId)

  // 首轮仅挂载不到 100 Token 的轻量风格索引与三阶段流程；具体风格规范由模型按需调 pencil_get_style_guide 读取
  const skillContext = isFirstTurn ? `\n\n<design_skill>\n${openPencilDesignSkill.trim()}\n</design_skill>` : ''
  const enrichedPrompt = `${prompt.trim()}\n\n[当前 OpenPencil 画布：${canvasName} (${canvasId})，开始绘制前请先按需调用 pencil_get_style_guide 读取对应风格规范]${skillContext}`

  const maxRounds = await resolveMaxRounds()

  for await (const event of streamChat(
    connection,
    activeConversationId,
    enrichedPrompt,
    maxRounds,
    [],
    [],
    signal
  )) {
    if (signal?.aborted) break
    await handleEvent(event, connection, handlers, signal)
  }

  return activeConversationId
}

async function handleEvent(
  event: ChatStreamEvent,
  connection: HubConnection,
  handlers: DesignAgentHandlers,
  signal?: AbortSignal
): Promise<void> {
  switch (event.event) {
    case 'thought_start':
      handlers.thoughtStart(event.content ?? '')
      return
    case 'thought_delta':
      handlers.thoughtDelta(event.content ?? '')
      return
    case 'message_delta':
      handlers.delta(event.content ?? '')
      return
    case 'tool_call':
      await executeToolCall(event, connection, handlers, signal)
      return
    case 'tool_result':
      handlers.toolResult(event.toolCallId ?? '', event.result ?? '', event.failed === true)
      return
    case 'error':
      throw new Error(event.message ?? 'Agent 执行失败')
    default:
      return
  }
}

async function executeToolCall(
  event: ChatStreamEvent,
  connection: HubConnection,
  handlers: DesignAgentHandlers,
  signal?: AbortSignal
): Promise<void> {
  const callId = event.toolCallId ?? ''
  const name = event.toolName ?? ''
  const args = (event.args ?? {}) as Record<string, unknown>

  handlers.toolStart(callId, name, args)

  const tool = toolRegistry.get(name, MICRO_APP_IDS.design)
  let content: string
  let images: AgentImage[] | undefined
  let failed = false

  if (!tool) {
    content = `本端未注册工具：${name}`
    failed = true
  } else {
    try {
      const outcome = toOutcome(await tool.execute(args))
      content = outcome.content
      images = outcome.images
    } catch (error) {
      content = error instanceof Error ? error.message : String(error)
      failed = true
    }
  }

  handlers.toolResult(callId, content, failed, images)
  if (signal?.aborted) return
  await submitToolResult(connection, callId, content, failed, images)
}
