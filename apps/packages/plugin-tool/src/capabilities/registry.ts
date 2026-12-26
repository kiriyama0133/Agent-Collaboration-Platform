import {
  CAPABILITY_REGISTRY_KEY,
  type CapabilityEntry,
} from '../contracts/capabilities'
import type { CapabilityRegistry } from '../interfaces/capabilities'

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
