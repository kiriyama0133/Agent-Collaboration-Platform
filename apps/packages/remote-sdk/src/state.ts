import { defineStore } from 'pinia'
import {
  FONT_SIZE_PX,
  globalStore,
  pinia,
  type FontSize,
  type GlobalStoreInstance,
  type GlobalUserProfile,
  type LocaleCode,
  type ThemeMode,
  type UserStatus,
} from '@agent/app-state'

export {
  FONT_SIZE_PX,
  globalStore,
  pinia,
  type FontSize,
  type GlobalStoreInstance,
  type GlobalUserProfile,
  type LocaleCode,
  type ThemeMode,
  type UserStatus,
}

const REMOTE_STORE_REGISTRY_KEY = Symbol.for('@kiriyama-agent/remote-sdk/remote-stores')

function getStoreDisposers(): Map<string, Set<() => void>> {
  const host = globalThis as Record<PropertyKey, unknown>
  let registry = host[REMOTE_STORE_REGISTRY_KEY] as Map<string, Set<() => void>> | undefined
  if (!registry) {
    registry = new Map()
    host[REMOTE_STORE_REGISTRY_KEY] = registry
  }
  return registry
}

/**
 * 获取宿主共享全局状态（唯一权威数据源：用户信息、主题、语言、字号等）。
 * 底层复用 Module Federation 单例 `@agent/app-state`，严禁微应用自建全局状态副本。
 */
export function useSharedState(): GlobalStoreInstance {
  return globalStore
}

/**
 * 为微应用构造命名空间隔离的 Pinia Store ID（`remote:<appId>:<storeName>`），
 * 防止不同开发者编写的微应用在共享单例 Pinia 实例上发生 Store ID 冲突。
 */
export function remoteStoreId(appId: string, storeName: string): string {
  const cleanApp = appId.trim()
  const cleanStore = storeName.trim()
  if (!cleanApp || !cleanStore) {
    throw new Error('defineRemoteStore 需要非空的 appId 与 storeName')
  }
  return `remote:${cleanApp}:${cleanStore}`
}

/**
 * 定义微应用内部隔离的 Pinia Setup Store：
 * - 自动按 `remote:<appId>:<storeName>` 隔离命名空间，零跨应用冲突；
 * - 返回的 hook 默认绑定共享单例 `pinia`，在 Vue 组件外（如 service / 工具桥）亦可安全调用；
 * - 自动登记回收句柄，微应用卸载/禁用/OTA 升级时由 `disposeRemoteStores(appId)` 统一销毁。
 */
export function defineRemoteStore<SS>(
  appId: string,
  storeName: string,
  setup: () => SS
) {
  const cleanApp = appId.trim()
  const id = remoteStoreId(cleanApp, storeName)
  const useStore = defineStore(id, setup)
  let tracked = false

  return () => {
    const instance = useStore(pinia)
    if (!tracked) {
      tracked = true
      const registry = getStoreDisposers()
      let set = registry.get(cleanApp)
      if (!set) {
        set = new Set()
        registry.set(cleanApp, set)
      }
      set.add(() => {
        tracked = false
        instance.$dispose()
      })
    }
    return instance
  }
}

/**
 * 生成按微应用隔离的持久化键名（供 composable 内部存储使用）。
 */
export function remoteStorageKey(appId: string, key: string): string {
  return `kiriyama.remote.${appId.trim()}.${key.trim()}`
}

/**
 * 微应用卸载、禁用或 OTA 升级时，回收其所有隔离的 Pinia Store 实例，避免内存与状态残留。
 */
export function disposeRemoteStores(appId: string): number {
  const cleanApp = appId.trim()
  const registry = getStoreDisposers()
  const disposers = registry.get(cleanApp)
  if (!disposers) return 0

  let count = 0
  for (const dispose of disposers) {
    dispose()
    count += 1
  }
  registry.delete(cleanApp)
  return count
}
