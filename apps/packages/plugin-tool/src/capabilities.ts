/**
 * 同渲染进程微应用能力共享注册表（基于 `Symbol.for` 全局单例，跨 Module Federation 与动态 `blob:` 插件共享）。
 *
 * - 微应用挂载时通过 `registerCapability(appId, capabilityId, instance)`（或 `remote-sdk` 的 `registerRemoteCapability`）暴露能力；
 * - 微应用禁用、卸载或 OTA 热更新时，宿主通过 `disposeAppCapabilities(appId)` 自动批量回收，杜绝闭包泄漏与悬空引用；
 * - 插件工具与 UI 扩展通过 `ctx.getCapability(capabilityId)` 或响应式 `useCapability(capabilityId)` 消费。
 */
export const CAPABILITY_REGISTRY_KEY = Symbol.for('@kiriyama-agent/capabilities')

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
