import type { Component } from 'vue'
import type { PluginAppId, PluginPlatform } from './manifest'

/**
 * 宿主向浏览器/渲染进程注入的共享 UI 运行时单例键。
 * 动态安装的插件（通过 blob: ESM 加载）通过该全局表与宿主共享同一个 Vue 与 Design System 实例，
 * 避免裸模块标识符在 blob: 中无法解析，同时避免重复打包多份 Vue 破坏响应式上下文。
 */
export const PLUGIN_UI_RUNTIME_KEY = Symbol.for('@kiriyama-agent/plugin-tool/ui-runtime')

export interface PluginUiRuntimeBridge {
  readonly vue: Record<string, unknown>
  readonly designSystem: Record<string, unknown>
}

export interface PluginPromptAttachment {
  name: string
  mediaType: string
  dataUrl: string
  size: number
}

/**
 * 插件向聊天输入框（如 composer:toolbar 槽位）注入的上下文条目（Chip + Prompt 提示 + 可选多模态图片附件）
 */
export interface PluginPromptContribution {
  /** 全局唯一贡献项 ID，例如 `openpencil:canvas-starter` */
  id: string
  /** 来源插件 ID，例如 `com.kiriyama.openpencil-studio` */
  pluginId: string
  /** 输入框上方 Chip 展示文案 */
  label: string
  /** 悬浮提示信息 */
  tooltip?: string
  /** 发送消息时拼入用户 Prompt 的结构化说明 */
  promptNote: string
  /** 发送消息前按需生成的图片或文件附件（如实时渲染的 PNG 快照） */
  resolveAttachments?: () => Promise<PluginPromptAttachment[]> | PluginPromptAttachment[]
}

/**
 * 标准槽位 `composer:toolbar` 传递给扩展组件的上下文契约
 */
export interface ComposerToolbarSlotContext {
  readonly disabled?: boolean
  readonly contributions: readonly PluginPromptContribution[]
  upsertContribution(item: PluginPromptContribution): void
  removeContribution(id: string): void
  toggleContribution(item: PluginPromptContribution): void
  hasContribution(id: string): boolean
}

export interface PluginUiMountProps<
  TSlotContext = Record<string, unknown>,
  TConfig extends Record<string, unknown> = Record<string, unknown>,
> {
  readonly pluginId: string
  readonly appId: string
  readonly slot: string
  readonly config: Readonly<TConfig>
  readonly context: TSlotContext
}

export interface DefineUiExtensionOptions {
  /** 扩展组件在插件内的唯一标识，例如 `agent-canvas-picker` */
  id: string
  /** 目标宿主插槽名，例如 `composer:toolbar` */
  slot: string
  /** 允许挂载的宿主平台（缺省继承插件 platforms） */
  platforms?: readonly PluginPlatform[]
  /** 允许挂载的微应用 ID 列表（例如 `['remote-agent']`，缺省继承插件 appIds） */
  appIds?: readonly PluginAppId[]
  /** 同一插槽内多个扩展组件的排序权重（越小越靠前，默认 0） */
  order?: number
  /** Vue 组件定义（接收 `PluginUiMountProps<TSlotContext, TConfig>` 作为 props） */
  component: Component
}

export interface DefinedUiExtension {
  readonly id: string
  readonly slot: string
  readonly platforms?: readonly PluginPlatform[]
  readonly appIds?: readonly PluginAppId[]
  readonly order: number
  readonly component: Component
}

export function getPluginUiRuntime(): PluginUiRuntimeBridge | undefined {
  return (globalThis as Record<PropertyKey, unknown>)[PLUGIN_UI_RUNTIME_KEY] as
    | PluginUiRuntimeBridge
    | undefined
}
