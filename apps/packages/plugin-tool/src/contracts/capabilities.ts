/**
 * 同渲染进程微应用能力共享契约与标准能力 ID（纯模型与常量）。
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

export interface CapabilityEntry<T = unknown> {
  readonly appId: string
  readonly capabilityId: string
  readonly instance: T
}
