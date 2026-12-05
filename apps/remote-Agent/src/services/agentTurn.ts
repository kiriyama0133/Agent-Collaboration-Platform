import { submitToolResult, streamChat, type ChatAttachmentDto, type ChatStreamEvent, type HubConnection } from '@agent/api-client'
import { toOutcome, type AgentFileChange, type AgentImage } from '@agent/tools'
import { connect, getTool, resolveAgentLimits } from './agentSession'
import type { CanvasReference } from './canvasMentions'

export interface AgentTurnContext {
  /** 会话由 store 先建好：新建和恢复走同一条流，这里不再自己决定写进哪条 */
  conversationId: string
  prompt: string
  /** @ 引用到的文件路径。只给路径不给内容：模型自己用工具读，免得一次提问塞进整份工作区 */
  references?: string[]
  /** 引用的 OpenPencil 画布实例，供开发 Agent 读取结构或导出 SVG/PNG */
  canvasReferences?: CanvasReference[]
  /** 随这条提问一起发的图片（粘贴 / 截图） */
  attachments?: ChatAttachmentDto[]
  filePath?: string
  fileName?: string
}

export interface AgentTurnHandlers {
  thoughtStart(text: string): void
  thoughtDelta(text: string): void
  toolStart(callId: string, name: string, args: Record<string, unknown>): void
  toolResult(callId: string, result: string, failed: boolean, change?: AgentFileChange, images?: AgentImage[]): void
  delta(text: string): void
  /** 工具改了文件后立刻回调：编辑器要马上反映，不能等下一条消息 */
  fileChanged(change: AgentFileChange): void
}

/**
 * 一轮 agent 对话：把提示词送进 SignalR 流，遇到 tool_call 就在本端执行再回填。
 * 工具实现在浏览器里（OPFS），后端全程不碰文件——它只知道名字和 Schema。
 */
export async function streamAgentTurn(
  context: AgentTurnContext,
  handlers: AgentTurnHandlers,
  signal?: AbortSignal
): Promise<void> {
  const connection = await connect()
  if (signal?.aborted) return
  const limits = await resolveAgentLimits()
  if (signal?.aborted) return

  for await (const event of streamChat(
    connection,
    context.conversationId,
    buildPrompt(context),
    limits.maxRounds,
    context.attachments ?? [],
    [],
    signal
  )) {
    if (signal?.aborted) break
    await handleEvent(event, connection, handlers, signal)
  }
}

/** 一轮要发出去的东西：正文 + @ 引用的文件 + 引用的画布 + 图片。输入框和 store 都只认这个形状 */
export interface AgentPrompt {
  text: string
  references: string[]
  canvasReferences?: CanvasReference[]
  attachments: ChatAttachmentDto[]
}

/** 模型看不到编辑器状态，把引用与当前文件带上，否则「改这个」它只能靠猜 */
function buildPrompt(context: AgentTurnContext): string {
  const notes: string[] = []

  if (context.references && context.references.length > 0) {
    notes.push(`[引用文件]\n${context.references.map((path) => `- ${path}`).join('\n')}`)
  }
  if (context.canvasReferences && context.canvasReferences.length > 0) {
    notes.push(
      `[引用 OpenPencil 画布]\n${context.canvasReferences
        .map((item) => `- ${item.name} (canvasId: ${item.id})`)
        .join('\n')}\n请优先一次性调用 pencil_get_design_bundle 同步读取画布的完整层级结构树、语义 Token、SVG 代码与视觉预览图，无需逐个节点反复查询。`
    )
  }
  if (context.filePath) notes.push(`[当前打开的文件：${context.filePath}]`)

  // 只发图片或只引用画布是合法的，但后端不接受空 prompt
  const body =
    context.prompt.trim() ||
    ((context.attachments?.length ?? 0) > 0 || (context.canvasReferences?.length ?? 0) > 0
      ? '（见引用画布/附图）'
      : '')

  return notes.length > 0 ? `${body}\n\n${notes.join('\n\n')}` : body
}

async function handleEvent(
  event: ChatStreamEvent,
  connection: HubConnection,
  handlers: AgentTurnHandlers,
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
      await runTool(event, connection, handlers, signal)
      return
    case 'tool_result':
      handlers.toolResult(event.toolCallId ?? '', event.result ?? '', event.failed === true)
      return
    case 'error':
      throw new Error(event.message ?? 'Agent 执行失败')
    default:
      // turn_started / usage / turn_finished 是给 trace 和计费用的，对话区不渲染
      return
  }
}

async function runTool(
  event: ChatStreamEvent,
  connection: HubConnection,
  handlers: AgentTurnHandlers,
  signal?: AbortSignal
): Promise<void> {
  const callId = event.toolCallId ?? ''
  const name = event.toolName ?? ''
  const args = (event.args ?? {}) as Record<string, unknown>

  handlers.toolStart(callId, name, args)

  const tool = getTool(name)
  let content: string
  let change: AgentFileChange | undefined
  let images: AgentImage[] | undefined
  let failed = false

  if (!tool) {
    // 模型可能调用了本端没上报的工具（比如另一端的写工具），如实告诉它
    content = `本端没有名为 ${name} 的工具`
    failed = true
  } else {
    try {
      const outcome = toOutcome(await tool.execute(args))
      content = outcome.content
      change = outcome.change
      images = outcome.images
    } catch (error) {
      content = error instanceof Error ? error.message : String(error)
      failed = true
    }
  }

  // 先刷 UI 再回填：文件已经落盘，这一刻用户看到的内容就该是新的，哪怕这一轮随后被取消
  if (change) handlers.fileChanged(change)
  handlers.toolResult(callId, content, failed, change, images)

  if (signal?.aborted) return

  // 不回填后端那一轮会一直等到 90 秒超时；失败也必须回，模型看到失败会换个做法
  const accepted = await submitToolResult(connection, callId, content, failed, images ?? [])

  // 服务端回 false = 这一轮已经不认这个 callId（重连换了连接 / turn 被取消 / 等待超时）。
  // 不抛：结果是陈旧的，用户不需要为此看到一次故障，但排查时要留痕
  if (!accepted) {
    console.warn(`[agent] 服务端丢弃了陈旧的工具结果：${callId}`)
  }
}
