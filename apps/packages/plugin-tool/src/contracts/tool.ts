/**
 * 插件工具执行结果数据契约（纯模型）。
 */

export interface ToolFileChange {
  path: string
  before: string
  after: string
}

export interface ToolImageOutput {
  name: string
  mediaType: string
  dataUrl: string
  size: number
}

export interface ToolExecutionResult {
  content: string
  change?: ToolFileChange
  images?: ToolImageOutput[]
}

export type ToolReturnValue = string | ToolExecutionResult
