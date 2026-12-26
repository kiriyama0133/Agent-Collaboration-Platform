import type { Component, Ref } from 'vue'
import type { ToolExecutionResult } from '@kiriyama-agent/plugin-tool'
import type { MafBridge, StoreBridge } from '@agent/platform'
import type {
  RemoteDockWidget,
  RemoteNavBadge,
  RemoteNavigationPayload,
  RemoteNavMetaPatch,
  RemotePickPathOptions,
  RemoteSettingsSection,
  RemoteToastOptions,
  ShellSlotName,
} from '../contracts/host'
import type { RemoteAppPermission } from '../contracts/manifest'

export interface RemoteLifecycleHooks {
  onActivate?: (payload: RemoteNavigationPayload) => void | Promise<void>
  onBeforeDeactivate?: (nextAppId: string) => boolean | Promise<boolean>
  onSidebarCollapsedChange?: (collapsed: boolean) => void
}

/** 受控 IPC / Node.js 桥接接口 */
export interface RemoteIpcBridge {
  readonly isAvailable: boolean
  readonly maf: MafBridge
  readonly store: StoreBridge
  hasPermission(permission: RemoteAppPermission): boolean
  invokePluginTool(
    pluginId: string,
    toolName: string,
    args?: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<ToolExecutionResult>
  readPrivateFile(relativePath: string): Promise<string | null>
  writePrivateFile(relativePath: string, content: string): Promise<void>
  pickPath(options?: RemotePickPathOptions): Promise<string | null>
  openExternal(url: string): Promise<void>
}

/** 宿主向微应用注入的统一通信、共享容器与受控 IPC 契约 */
export interface RemoteHostContext {
  readonly appId: string
  readonly isActive: Readonly<Ref<boolean>>
  readonly isSidebarCollapsed: Readonly<Ref<boolean>>
  readonly ipc: RemoteIpcBridge
  registerSlotComponent(slot: ShellSlotName, component: Component): () => void
  registerDockWidget(widget: RemoteDockWidget): () => void
  registerSettingsSection(section: RemoteSettingsSection): () => void
  registerCapability<T>(capabilityId: string, instance: T): () => void
  setNavBadge(badge: RemoteNavBadge | null): void
  setNavMeta(patch: RemoteNavMetaPatch): void
  registerLifecycle(hooks: RemoteLifecycleHooks): () => void
  navigate(targetAppId: string, params?: Record<string, unknown>): Promise<boolean>
  notify(options: RemoteToastOptions): void
  openSettings(section?: string): void
}
