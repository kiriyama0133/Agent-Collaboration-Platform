import { getCurrentScope, onScopeDispose } from 'vue'
import {
  CAPABILITY_REGISTRY_KEY,
  HOST_APPS_CAPABILITY_ID,
  disposeAppCapabilities,
  getCapability,
  onCapabilitiesChange,
  registerCapability,
  type CapabilityEntry,
  type CapabilityRegistry,
  type HostAppInfo,
  type HostAppsCapability,
  type HostToastOptions,
} from '@kiriyama-agent/plugin-tool'
import { useCapability } from '@kiriyama-agent/plugin-tool/ui'

export {
  CAPABILITY_REGISTRY_KEY,
  HOST_APPS_CAPABILITY_ID,
  onCapabilitiesChange,
  useCapability,
  type CapabilityEntry,
  type CapabilityRegistry,
  type HostAppInfo,
  type HostAppsCapability,
  type HostToastOptions,
}

/** 响应式获取宿主应用操作能力（跨应用跳转、应用列表、全局通知、设置面板） */
export function useHostApps() {
  return useCapability<HostAppsCapability>(HOST_APPS_CAPABILITY_ID)
}

/**
 * 向同渲染进程插件与其他微应用暴露本微应用的能力实例：
 * - 若在 Vue 组件 `setup()` 或 `defineRemoteStore` 作用域内调用，作用域销毁时自动注销；
 * - 微应用禁用、卸载或 OTA 热更新时，宿主调用 `disposeRemoteCapabilities(appId)` 统一兜底回收。
 */
export function registerRemoteCapability<T>(
  appId: string,
  capabilityId: string,
  instance: T
): () => void {
  const unregister = registerCapability(appId, capabilityId, instance)
  if (getCurrentScope()) {
    onScopeDispose(unregister)
  }
  return unregister
}

export function getRemoteCapability<T = unknown>(capabilityId: string): T | undefined {
  return getCapability<T>(capabilityId)
}

export function disposeRemoteCapabilities(appId: string): number {
  return disposeAppCapabilities(appId)
}
