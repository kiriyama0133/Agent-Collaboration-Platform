export {
  CAPABILITY_REGISTRY_KEY,
  HOST_APPS_CAPABILITY_ID,
  type CapabilityEntry,
  type HostAppInfo,
  type HostToastOptions,
} from './contracts/capabilities'
export type { CapabilityRegistry, HostAppsCapability } from './interfaces/capabilities'
export { getCapability, onCapabilitiesChange } from './capabilities/registry'
export { useCapability } from './capabilities/useCapability'
export { defineUiExtension } from './plugin/define'
export {
  PLUGIN_UI_RUNTIME_KEY,
  type DefinedUiExtension,
  type DefineUiExtensionOptions,
  type PluginSlotContextMap,
  type PluginSlotName,
  type PluginUiMountProps,
  type SlotContextOf,
} from './contracts/ui'
export type { PluginUiRuntimeBridge } from './interfaces/ui'
export { getPluginUiRuntime } from './ui/runtime'
