/**
 * 可选的平台统一设计系统入口（`@kiriyama-agent/remote-sdk/ui`）。
 */
export * from '@agent/design-system'
export type { McpServerPreset } from './contracts/mcp'
export { default as McpSettingsPanel } from './ui/McpSettingsPanel.vue'
export { ensurePluginUiRuntime, PluginSlot } from './ui/pluginSlot'
