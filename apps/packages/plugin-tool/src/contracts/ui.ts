import type { Component } from 'vue'
import type { PluginAppId, PluginPlatform } from './manifest'

/**
 * 宿主向浏览器/渲染进程注入的共享 UI 运行时单例键。
 */
export const PLUGIN_UI_RUNTIME_KEY = Symbol.for('@kiriyama-agent/plugin-tool/ui-runtime')

/**
 * 开放的插槽上下文注册表（通过 TypeScript Module Augmentation 由各微应用自行扩展）。
 * SDK 本身保持零业务字段，不感知任何具体微应用的 Slot Schema。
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
  id: string
  slot: string
  platforms?: readonly PluginPlatform[]
  appIds?: readonly PluginAppId[]
  order?: number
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
