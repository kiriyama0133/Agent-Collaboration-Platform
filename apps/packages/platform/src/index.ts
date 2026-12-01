/**
 * 运行平台判定。整个前端只允许这里有「我跑在 web 还是桌面」这个知识，
 * 业务代码读的是能力（capabilities），不是平台名。
 */

/** 桌面端 preload 注入的桥。它与 FS 后端的选择必须同源，不能各判一套 */
export const DESKTOP_BRIDGE_KEY = 'agentBridge'

export type RuntimeKind = 'web' | 'desktop'

/** 工作区导出：web 只能打压缩包下载，desktop 才能落到用户选的本地目录 */
export type WorkspaceExportMode = 'archive' | 'native'

export interface RuntimeCapabilities {
  storage: 'opfs' | 'native'
  workspaceExport: WorkspaceExportMode
}

export interface RuntimeInfo {
  kind: RuntimeKind
  capabilities: RuntimeCapabilities
}

const WEB: RuntimeInfo = {
  kind: 'web',
  capabilities: { storage: 'opfs', workspaceExport: 'archive' },
}

const DESKTOP: RuntimeInfo = {
  kind: 'desktop',
  capabilities: { storage: 'native', workspaceExport: 'native' },
}

let cached: RuntimeInfo | undefined

/**
 * 只看 preload 有没有注入 `window.agentBridge`，不看 UA：
 * Electron 的 UA 里也带 Chrome，靠它猜必然误判；
 * 而「有没有桥」本身就已经决定了 FS 后端，判定依据只能有一个。
 */
export function detectRuntime(): RuntimeInfo {
  cached ??= hasDesktopBridge() ? DESKTOP : WEB
  return cached
}

export function hasDesktopBridge(): boolean {
  return typeof window !== 'undefined' && DESKTOP_BRIDGE_KEY in window
}
