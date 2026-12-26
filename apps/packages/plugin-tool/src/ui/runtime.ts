import { PLUGIN_UI_RUNTIME_KEY } from '../contracts/ui'
import type { PluginUiRuntimeBridge } from '../interfaces/ui'

export function getPluginUiRuntime(): PluginUiRuntimeBridge | undefined {
  return (globalThis as Record<PropertyKey, unknown>)[PLUGIN_UI_RUNTIME_KEY] as
    | PluginUiRuntimeBridge
    | undefined
}
