import { DESKTOP_BRIDGE_KEY, type RuntimeInfo } from '../contracts/runtime'

const WEB: RuntimeInfo = {
  kind: 'web',
  capabilities: {
    storage: 'opfs',
    workspaceExport: 'archive',
    workspaceRefresh: true,
    shell: false,
  },
}

function desktopInfo(): RuntimeInfo {
  const bridge = (window as { agentBridge?: { shell?: unknown } }).agentBridge

  return {
    kind: 'desktop',
    capabilities: {
      storage: 'native',
      workspaceExport: 'native',
      workspaceRefresh: false,
      shell: typeof bridge?.shell === 'function',
    },
  }
}

let cached: RuntimeInfo | undefined

/** 只看 preload 有没有注入 `window.agentBridge`，不靠 UA 猜测 */
export function detectRuntime(): RuntimeInfo {
  cached ??= hasDesktopBridge() ? desktopInfo() : WEB
  return cached
}

export function hasDesktopBridge(): boolean {
  return typeof window !== 'undefined' && DESKTOP_BRIDGE_KEY in window
}
