/**
 * 前端工具的统一契约。这三个字段会被原样送到后端、再进模型 prompt：
 * 名字进 function.name，描述进 function.description，parameters 进 parameters。
 *
 * 注意这里**不描述执行**：工具实现在各自拥有能力的一端（OPFS / Electron 主进程 / DOM / MCP），
 * 后端只拿到声明，调用时再把参数送回来。
 */
export interface AgentToolDefinition {
  name: string
  description: string
  /** JSON Schema；必须是 type=object，后端会校验形状否则整条丢弃 */
  parameters: Record<string, unknown>
}

/** 一次落盘的前后快照。只给 UI 渲染 diff，永远不进模型上下文（否则一轮改动要花两份 token） */
export interface AgentFileChange {
  path: string
  before: string
  after: string
}

/**
 * 工具产出的图片（截图等）。工具结果本身只能是文本，图片要单独回填：
 * 后端会把它补成一条带 image content 的消息，模型才真的看得见。
 */
export interface AgentImage {
  name: string
  /** image/png | image/jpeg | image/webp */
  mediaType: string
  /** data:image/jpeg;base64,... */
  dataUrl: string
  size: number
}

export interface AgentToolOutcome {
  /** 回填给模型的纯文本 */
  content: string
  /** 有实际内容变化时才带；写同样的内容不算变更 */
  change?: AgentFileChange
  /** 截图之类的图片产出；只给模型看，不落盘 */
  images?: AgentImage[]
}

export interface AgentTool {
  definition: AgentToolDefinition
  /** 抛错由调用方翻成 failed=true 的结果，不必自己吞 */
  execute(args: Record<string, unknown>): Promise<string | AgentToolOutcome>
}

/**
 * 工具提供者契约：每个能力域（文件系统、Shell、截图、未来的 MCP Server）各自实现一个 provider，
 * 注册到 ToolRegistry 后自动汇总上报，彼此不直接耦合。
 */
export interface ToolProvider {
  /** 唯一标识；同 id 重复注册会替换旧 provider（例如设置变更后重建工具边界） */
  readonly id: string
  getTools(): readonly AgentTool[]
  /** 可选：provider 内部工具清单变化时主动通知注册表，返回取消订阅函数 */
  subscribe?(onChange: () => void): () => void
}

export function toOutcome(result: string | AgentToolOutcome): AgentToolOutcome {
  return typeof result === 'string' ? { content: result } : result
}

export function createStaticToolProvider(id: string, tools: readonly AgentTool[]): ToolProvider {
  const snapshot = [...tools]
  return {
    id,
    getTools: () => snapshot,
  }
}
