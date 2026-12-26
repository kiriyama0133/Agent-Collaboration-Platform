export { z } from 'zod'

// --- Contracts ---
export {
  CAPABILITY_REGISTRY_KEY,
  HOST_APPS_CAPABILITY_ID,
  type CapabilityEntry,
  type HostAppInfo,
  type HostToastOptions,
} from './contracts/capabilities'

export {
  parsePluginManifest,
  pluginAppIdSchema,
  pluginConfigFieldSchema,
  pluginConfigFieldTypeSchema,
  pluginDependencySchema,
  pluginManifestSchema,
  pluginPlatformSchema,
  pluginRuntimeSchema,
  pluginSkillEntrySchema,
  pluginSkillModeSchema,
  pluginToolEntrySchema,
  pluginUiExtensionSchema,
  type PluginAppId,
  type PluginConfigField,
  type PluginConfigFieldType,
  type PluginDependency,
  type PluginManifest,
  type PluginPlatform,
  type PluginRuntime,
  type PluginSkillEntry,
  type PluginSkillMode,
  type PluginToolEntry,
  type PluginUiExtensionEntry,
} from './contracts/manifest'

export type {
  ToolExecutionResult,
  ToolFileChange,
  ToolImageOutput,
  ToolReturnValue,
} from './contracts/tool'

export {
  PLUGIN_UI_RUNTIME_KEY,
  type DefinedUiExtension,
  type DefineUiExtensionOptions,
  type PluginSlotContextMap,
  type PluginSlotName,
  type PluginUiMountProps,
  type SlotContextOf,
} from './contracts/ui'

// --- Interfaces ---
export type { CapabilityRegistry, HostAppsCapability } from './interfaces/capabilities'
export type { ToolContext, ToolLogger } from './interfaces/context'
export type {
  AnyDefinedUiExtension,
  DefinedPlugin,
  DefinedTool,
  DefinedToolPlugin,
  DefinePluginOptions,
  DefineToolOptions,
} from './interfaces/plugin'
export type { PluginUiRuntimeBridge } from './interfaces/ui'

// --- Implementations ---
export {
  disposeAppCapabilities,
  getCapability,
  getCapabilityRegistry,
  onCapabilitiesChange,
  registerCapability,
} from './capabilities/registry'

export {
  definePlugin,
  defineTool,
  defineUiExtension,
  normalizeToolResult,
  zodToToolJsonSchema,
} from './plugin/define'
export { generatePluginGuid } from './plugin/guid'
export { createStderrLogger } from './plugin/logger'
export { getPluginUiRuntime } from './ui/runtime'
