/**
 * 前端工具的契约。这三个字段会被原样送到后端、再进模型 prompt：
 * 名字进 function.name，描述进 function.description，parameters 进 parameters。
 *
 * 注意这里**不描述执行**：工具实现在持有文件系统的那一端，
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

export interface AgentToolOutcome {
  /** 回填给模型的纯文本 */
  content: string
  /** 有实际内容变化时才带；写同样的内容不算变更 */
  change?: AgentFileChange
}

export interface AgentTool {
  definition: AgentToolDefinition
  /** 抛错由调用方翻成 failed=true 的结果，不必自己吞 */
  execute(args: Record<string, unknown>): Promise<string | AgentToolOutcome>
}

export function toOutcome(result: string | AgentToolOutcome): AgentToolOutcome {
  return typeof result === 'string' ? { content: result } : result
}
