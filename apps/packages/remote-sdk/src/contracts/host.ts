import type { Component, InjectionKey } from 'vue'
import type { DockRegion, DockVisibilityScope } from './manifest'
import type { RemoteHostContext } from '../interfaces/host'

/** 宿主共享容器支持的插槽位置 */
export type ShellSlotName = 'sidebar' | 'nav-actions' | 'titlebar-actions'

export interface RemoteNavigationPayload {
  params?: Record<string, unknown>
  sourceAppId?: string
}

export interface RemoteToastAction {
  label: string
  onClick: () => void
}

export interface RemoteToastOptions {
  type?: 'info' | 'success' | 'warning' | 'error'
  title: string
  description?: string
  action?: RemoteToastAction
}

export type RemoteNavBadgeTone = 'neutral' | 'busy' | 'warning' | 'success' | 'error'

export interface RemoteNavBadgeDescriptor {
  label: string
  tone?: RemoteNavBadgeTone
  tooltip?: string
}

export type RemoteNavBadge = string | number | RemoteNavBadgeDescriptor

export interface RemoteNavMetaPatch {
  label?: string
  icon?: string
}

/** 微应用动态注册到宿主全局设置面板（SettingsPanel）的设置页签 */
export interface RemoteSettingsSection {
  id: string
  label: string
  icon?: string
  order?: number
  component: Component
}

/** 微应用动态注册到宿主顶部/底部固定高度 Dock 栏的组件 */
export interface RemoteDockWidget {
  id: string
  region: DockRegion
  scope?: DockVisibilityScope
  order?: number
  component: Component
}

export interface RemotePickPathOptions {
  kind?: 'file' | 'directory'
  title?: string
  filters?: Array<{ name: string; extensions: string[] }>
}

/** 使用 Symbol.for 确保跨 Module Federation chunk 与动态加载的微应用拿到同一个注入键 */
export const REMOTE_HOST_CONTEXT_KEY: InjectionKey<RemoteHostContext> = Symbol.for(
  '@kiriyama-agent/remote-sdk/host-context'
)
