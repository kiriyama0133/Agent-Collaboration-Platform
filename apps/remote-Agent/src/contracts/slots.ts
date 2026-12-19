export interface PluginPromptAttachment {
  name: string
  mediaType: string
  dataUrl: string
  size: number
}

/**
 * 插件向 Agent 聊天输入框（`composer:toolbar` 槽位）注入的上下文条目
 */
export interface PluginPromptContribution {
  id: string
  pluginId: string
  label: string
  tooltip?: string
  promptNote: string
  resolveAttachments?: () => Promise<PluginPromptAttachment[]> | PluginPromptAttachment[]
}

/** `composer:toolbar` 槽位上下文契约（由 remote-Agent 定义与提供） */
export interface ComposerToolbarSlotContext {
  readonly disabled?: boolean
  readonly contributions: readonly PluginPromptContribution[]
  upsertContribution(item: PluginPromptContribution): void
  removeContribution(id: string): void
  toggleContribution(item: PluginPromptContribution): void
  hasContribution(id: string): boolean
}

export interface StudySlotGraphNode {
  readonly id: string
  readonly label: string
  readonly summary?: string
  readonly unitId?: string | null
}

export interface StudySlotGraphEdge {
  readonly from: string
  readonly to: string
  readonly label?: string | null
}

export interface StudySlotUnit {
  readonly id: string
  readonly concept: string
  readonly objective: string
  readonly mastery: string
}

/** `study:header-actions` 槽位上下文契约（由 remote-Agent 定义与提供） */
export interface StudyHeaderActionsSlotContext {
  readonly disabled?: boolean
  readonly learningObjective: string
  readonly graph: {
    readonly nodes: readonly StudySlotGraphNode[]
    readonly edges: readonly StudySlotGraphEdge[]
  }
  readonly units: readonly StudySlotUnit[]
  readonly activeUnitId: string | null
  submitPrompt(text: string): void
}

declare module '@kiriyama-agent/plugin-tool' {
  interface PluginSlotContextMap {
    'composer:toolbar': ComposerToolbarSlotContext
    'study:header-actions': StudyHeaderActionsSlotContext
  }
}
