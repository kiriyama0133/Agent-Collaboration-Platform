import { computed, getCurrentScope, onScopeDispose, ref, type ComputedRef } from 'vue'
import { getCapability, onCapabilitiesChange } from './capabilities'

/**
 * 响应式读取微应用暴露的同进程能力实例。
 * 当目标微应用注册、热更新替换或卸载回收该能力时，返回的 `ComputedRef` 会自动触发更新。
 */
export function useCapability<T = unknown>(capabilityId: string): ComputedRef<T | undefined> {
  const version = ref(0)

  if (getCurrentScope()) {
    const unsubscribe = onCapabilitiesChange(() => {
      version.value += 1
    })
    onScopeDispose(unsubscribe)
  }

  return computed(() => {
    void version.value
    return getCapability<T>(capabilityId)
  })
}
