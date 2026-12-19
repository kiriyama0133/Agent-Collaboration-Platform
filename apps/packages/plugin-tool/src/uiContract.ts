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

/**
 * 开放的插槽上下文注册表（通过 TypeScript Module Augmentation 由各微应用自行扩展）。
 * SDK 本身保持零业务字段，不感知任何具体微应用的 Slot Schema。
 *
 * @example
 * ```ts
 * declare module '@kiriyama-agent/plugin-tool' {
 *   interface PluginSlotContextMap {
 *     'composer:toolbar': MyComposerToolbarContext
 *   }
 * }
 * ```
 */
export interface PluginSlotContextMap {}

export type PluginSlotName = keyof PluginSlotContextMap | (string & {})

export type SlotContextOf<TSlot extends string> = TSlot extends keyof PluginSlotContextMap
  ? PluginSlotContextMap[TSlot]
  : Record<string, unknown>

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
