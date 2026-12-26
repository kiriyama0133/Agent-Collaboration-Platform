/**
 * 宿主向浏览器/渲染进程注入的共享 UI 运行时桥接接口。
 */
export interface PluginUiRuntimeBridge {
  readonly vue: Record<string, unknown>
  readonly designSystem: Record<string, unknown>
}
