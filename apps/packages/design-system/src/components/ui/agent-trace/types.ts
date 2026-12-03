export type AgentPhase = 'thinking' | 'generating' | 'tool_running' | 'finished' | 'error'
export type AgentStepKind = 'thought' | 'tool'
export type AgentStepStatus = 'running' | 'completed' | 'failed'

export interface AgentStepFileChange {
  path: string
  before: string
  after: string
}

export interface AgentStepImage {
  name: string
  dataUrl: string
}

export interface AgentStep {
  id: string
  kind: AgentStepKind
  status: AgentStepStatus
  /** thought 的推理文本，tool 步骤留空 */
  content: string
  toolName?: string
  args?: unknown
  result?: string
  /** 写工具留下的前后快照，可选；存在时展示文件 diff */
  change?: AgentStepFileChange
  /** 截图等工具产出的图片预览，可选 */
  images?: AgentStepImage[]
  durationMs?: number
}
