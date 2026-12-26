import type { HostAppInfo, HostToastOptions } from '../contracts/capabilities'

/**
 * 宿主应用操作能力接口：由 host-app 统一注册，供任意微应用或插件消费。
 */
export interface HostAppsCapability {
  listApps(): HostAppInfo[]
  navigate(targetAppId: string, params?: Record<string, unknown>): Promise<boolean>
  notify(options: HostToastOptions): void
  openSettings(section?: string): void
}

/** 同进程微应用能力注册表接口 */
export interface CapabilityRegistry {
  register<T>(appId: string, capabilityId: string, instance: T): () => void
  get<T = unknown>(capabilityId: string): T | undefined
  has(capabilityId: string): boolean
  disposeApp(appId: string): number
  subscribe(listener: () => void): () => void
}
