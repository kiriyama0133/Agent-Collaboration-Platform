import { HOST_CLAIM_BRIDGE_KEY } from '../contracts/runtime'
import type { HostPrivilegedBridge } from '../interfaces/host'

let claimedHostBridge: HostPrivilegedBridge | null | undefined

/** 宿主应用在同步启动期调用一次，收走跨应用特权通道并保存在宿主模块闭包内 */
export function claimHostBridge(): HostPrivilegedBridge | null {
  if (claimedHostBridge !== undefined) return claimedHostBridge
  if (typeof window === 'undefined') {
    claimedHostBridge = null
    return null
  }

  const claim = (window as unknown as Record<string, unknown>)[HOST_CLAIM_BRIDGE_KEY]
  if (typeof claim !== 'function') {
    claimedHostBridge = null
    return null
  }

  claimedHostBridge = (claim as () => HostPrivilegedBridge)()
  return claimedHostBridge
}
