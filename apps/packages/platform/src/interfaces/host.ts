import type { PluginToolInvokeResult } from '../contracts/plugins'
import type { DesktopPlatform } from '../contracts/runtime'
import type { RemoteAppsPrivateBridge } from './remoteApps'
import type { BoundStoreTransport } from './store'

/** 宿主一次性认领的跨应用特权桥接口 */
export interface HostPrivilegedBridge {
  invokeNative(appId: string, method: string, payloadJson: string): Promise<string>
  store: BoundStoreTransport
  invokePluginTool(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<PluginToolInvokeResult>
  remoteAppPrivate: RemoteAppsPrivateBridge
}

/** 无边框窗口的自绘标题栏最小控制接口 */
export interface DesktopWindowControls {
  platform: DesktopPlatform
  minimize(): void
  toggleMaximize(): void
  close(): void
  getState(): Promise<{ maximized: boolean }>
  onStateChange(listener: (state: { maximized: boolean }) => void): () => void
}
