import { getCurrentScope, onScopeDispose } from 'vue'
import {
  CAPABILITY_REGISTRY_KEY,
  disposeAppCapabilities,
  getCapability,
  onCapabilitiesChange,
  registerCapability,
  type CapabilityEntry,
  type CapabilityRegistry,
} from '@kiriyama-agent/plugin-tool'
import { useCapability } from '@kiriyama-agent/plugin-tool/ui'

export {
  CAPABILITY_REGISTRY_KEY,
  onCapabilitiesChange,
  useCapability,
  type CapabilityEntry,
  type CapabilityRegistry,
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
