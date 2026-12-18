/**
 * 可选的平台统一设计系统入口（`@kiriyama-agent/remote-sdk/ui`）。
 *
 * - 独立子路径导出：开发者不引入本入口时，构建产物完全不打包 `@agent/design-system`；
 * - 引入时通过 Module Federation `singleton: true` 与宿主共享同一份运行时（含统一 `toaster`）。
 */
export * from '@agent/design-system'
export { ensurePluginUiRuntime, PluginSlot } from './pluginUi'
export { McpSettingsPanel, type McpServerPreset } from './mcpSettings'
