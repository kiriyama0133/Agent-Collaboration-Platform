/**
 * 运行平台类型与能力声明契约（纯模型与常量）。
 */

/** 桌面端 preload 注入的公共非跨应用桥 */
export const DESKTOP_BRIDGE_KEY = 'agentBridge'

/** 仅允许宿主启动期一次性认领的特权桥入口名（认领后即失效，微应用无法二次获取） */
export const HOST_CLAIM_BRIDGE_KEY = '__claimHostBridge'

export type RuntimeKind = 'web' | 'desktop'

/** 只区分标题栏布局会不一样的三种；其他平台按 linux 处理 */
export type DesktopPlatform = 'darwin' | 'win32' | 'linux'

/** 工作区导出：web 只能打压缩包下载；desktop 的文件本来就在磁盘上 */
export type WorkspaceExportMode = 'archive' | 'native'

export interface RuntimeCapabilities {
  storage: 'opfs' | 'native'
  workspaceExport: WorkspaceExportMode
  workspaceRefresh: boolean
  shell: boolean
}

export interface RuntimeInfo {
  kind: RuntimeKind
  capabilities: RuntimeCapabilities
}
