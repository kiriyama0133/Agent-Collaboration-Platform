/**
 * 同渲染进程微应用能力共享注册表（基于 `Symbol.for` 全局单例，跨 Module Federation 与动态 `blob:` 插件共享）。
 *
 * - 微应用挂载时通过 `registerCapability(appId, capabilityId, instance)`（或 `remote-sdk` 的 `registerRemoteCapability`）暴露能力；
 * - 微应用禁用、卸载或 OTA 热更新时，宿主通过 `disposeAppCapabilities(appId)` 自动批量回收，杜绝闭包泄漏与悬空引用；
 * - 插件工具与 UI 扩展通过 `ctx.getCapability(capabilityId)` 或响应式 `useCapability(capabilityId)` 消费。
 */
export const CAPABILITY_REGISTRY_KEY = Symbol.for('@kiriyama-agent/capabilities')

/** 宿主（host-app）向微应用与插件暴露的应用操作能力标准 ID */
export const HOST_APPS_CAPABILITY_ID = 'com.kiriyama.host.apps'

export interface HostAppInfo {
  readonly id: string
  readonly name: string
  readonly enabled: boolean
  readonly active: boolean
}

export interface HostToastOptions {
  type?: 'info' | 'success' | 'warning' | 'error'
  title: string
  description?: string
  action?: {
    label: string
    onClick: () => void
  }
}

/**
 * 宿主应用操作能力：由 host-app 统一注册到能力表，
 * 供任意微应用或外部插件（UI 扩展 / 工具执行期）完成跨应用查询、跳转、通知与打开设置，
 * 避免微应用之间互相感知或硬编码跳转逻辑。
 */
export interface HostAppsCapability {
  /** 列出当前已注册的微应用及其启用/激活状态 */
  listApps(): HostAppInfo[]
  /** 跳转到指定微应用（返回 false 表示被拦截或目标不存在） */
  navigate(targetAppId: string, params?: Record<string, unknown>): Promise<boolean>
  /** 通过宿主统一 Toaster 发送通知 */
  notify(options: HostToastOptions): void
  /** 打开宿主全局设置面板 */
  openSettings(section?: string): void
}

export interface CapabilityEntry<T = unknown> {
  readonly appId: string
  readonly capabilityId: string
  readonly instance: T
}

export interface CapabilityRegistry {
  register<T>(appId: string, capabilityId: string, instance: T): () => void
  get<T = unknown>(capabilityId: string): T | undefined
  has(capabilityId: string): boolean
  disposeApp(appId: string): number
  subscribe(listener: () => void): () => void
}

function createCapabilityRegistry(): CapabilityRegistry {
  const entries = new Map<string, CapabilityEntry>()
  const listeners = new Set<() => void>()

  function notify(): void {
    for (const listener of Array.from(listeners)) {
      listener()
    }
  }

  return {
    register<T>(appId: string, capabilityId: string, instance: T): () => void {
      const cleanAppId = appId.trim()
      const cleanCapId = capabilityId.trim()
      if (!cleanAppId || !cleanCapId) {
        throw new Error('registerCapability 需要非空的 appId 与 capabilityId')
      }

      const entry: CapabilityEntry<T> = {
        appId: cleanAppId,
        capabilityId: cleanCapId,
        instance,
      }
      entries.set(cleanCapId, entry)
      notify()

      return () => {
        if (entries.get(cleanCapId) === entry) {
          entries.delete(cleanCapId)
          notify()
        }
      }
    },

    get<T = unknown>(capabilityId: string): T | undefined {
      const entry = entries.get(capabilityId.trim())
      return entry ? (entry.instance as T) : undefined
    },

    has(capabilityId: string): boolean {
      return entries.has(capabilityId.trim())
    },

    disposeApp(appId: string): number {
      const cleanAppId = appId.trim()
      if (!cleanAppId) return 0

      let removed = 0
      for (const [key, entry] of Array.from(entries.entries())) {
        if (entry.appId === cleanAppId) {
          entries.delete(key)
          removed += 1
        }
      }
      if (removed > 0) {
        notify()
      }
      return removed
    },

    subscribe(listener: () => void): () => void {
      listeners.add(listener)
      return () => {
        listeners.delete(listener)
      }
    },
  }
}

export function getCapabilityRegistry(): CapabilityRegistry {
  const bag = globalThis as Record<PropertyKey, unknown>
  let registry = bag[CAPABILITY_REGISTRY_KEY] as CapabilityRegistry | undefined
  if (!registry) {
    registry = createCapabilityRegistry()
    bag[CAPABILITY_REGISTRY_KEY] = registry
  }
  return registry
}

export function registerCapability<T>(appId: string, capabilityId: string, instance: T): () => void {
  return getCapabilityRegistry().register(appId, capabilityId, instance)
}

export function getCapability<T = unknown>(capabilityId: string): T | undefined {
  return getCapabilityRegistry().get<T>(capabilityId)
}

export function disposeAppCapabilities(appId: string): number {
  return getCapabilityRegistry().disposeApp(appId)
}

export function onCapabilitiesChange(listener: () => void): () => void {
  return getCapabilityRegistry().subscribe(listener)
}
