import { inject, provide, ref, type Component, type InjectionKey, type Ref } from 'vue'
import type { ToolExecutionResult } from '@kiriyama-agent/plugin-tool'
import {
  createUnavailableMafBridge,
  createUnavailableStoreBridge,
  type MafBridge,
  type StoreBridge,
} from '@agent/platform'
import { registerRemoteCapability } from './capabilities'
import type { DockRegion, DockVisibilityScope, RemoteAppPermission } from './manifest'

/** 宿主共享容器支持的插槽位置（组件及内部交互行为由微应用自行定义） */
export type ShellSlotName = 'sidebar' | 'nav-actions' | 'titlebar-actions'

export interface RemoteNavigationPayload {
  params?: Record<string, unknown>
  sourceAppId?: string
}

export interface RemoteLifecycleHooks {
  /** 切换到本微应用时触发（可接收跨应用跳转参数，如 { canvasId }） */
  onActivate?: (payload: RemoteNavigationPayload) => void | Promise<void>
  /** 即将切离本微应用时触发；返回 false 可拦截切换（如流式输出中或有未保存改动） */
  onBeforeDeactivate?: (nextAppId: string) => boolean | Promise<boolean>
  /** 宿主左侧导航栏折叠/展开状态变化 */
  onSidebarCollapsedChange?: (collapsed: boolean) => void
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
  /** 页签 ID（供 openSettings(id) 直接定位） */
  id: string
  /** 页签标题 */
  label: string
  /** 可选图标（'lucide:<name>' 或 data: URL） */
  icon?: string
  /** 排序权重，越小越靠前（默认 100） */
  order?: number
  /** 设置页签内容组件（由微应用自行定义） */
  component: Component
}

/** 微应用动态注册到宿主顶部/底部固定高度 Dock 栏的组件（支持全局常驻或仅激活时显示） */
export interface RemoteDockWidget {
  /** 组件唯一 ID（按 appId 命名空间隔离） */
  id: string
  /** 目标固定高度 Dock 区域（top-left/center/right 或 bottom-left/right） */
  region: DockRegion
  /** 'global' = 切走微应用后依然常驻（类似 VS Code 状态栏）；'active-app' = 仅本应用激活时显示 */
  scope?: DockVisibilityScope
  /** 同区域内升序排列（默认 100） */
  order?: number
  /** 微应用自行定义的 Vue 组件（宿主保证其包裹在固定高度容器内） */
  component: Component
}

export interface RemotePickPathOptions {
  kind?: 'file' | 'directory'
  title?: string
  filters?: Array<{ name: string; extensions: string[] }>
}

/**
 * 受控 IPC / Node.js 桥接契约：
 * - 严禁向微应用裸露原始 `ipcRenderer`；
 * - 所有调用均受 `app.manifest.json` 的 `permissions` 白名单与 Electron 主进程路径/超时门禁保护；
 * - 重度 Node.js 业务逻辑统一通过 `invokePluginTool` 委托给 `dependencies` 中声明的 `runtime: 'node'` 插件执行。
 */
export interface RemoteIpcBridge {
  /** 当前是否运行在具备桌面原生 IPC 能力的宿主环境（纯浏览器为 false） */
  readonly isAvailable: boolean
  /**
   * 进程内 Agent 运行时（会话 / 对话流 / 模型配置）。缺省实现返回 `maf_unavailable`，
   * 所以调用方不需要先判平台——错误会照常走到它们已有的错误路径上。
   */
  readonly maf: MafBridge
  /**
   * 本微应用专属的 SQLite（`<userData>/stores/<appId>.db`）。宿主只执行 SQL，
   * schema 与仓储在应用自己的包里，配合 `createStoreProxy` 交给 drizzle。
   */
  readonly store: StoreBridge
  /** 检查当前微应用是否已获授权某项原生能力 */
  hasPermission(permission: RemoteAppPermission): boolean
  /**
   * 调用 `manifest.dependencies` 中声明的 `runtime: 'node'` 工具插件（需权限 `plugin:invoke`），
   * 由 Electron 主进程隔离执行，自带路径穿越防护与超时控制。
   */
  invokePluginTool(
    pluginId: string,
    toolName: string,
    args?: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<ToolExecutionResult>
  /** 读取微应用专属沙箱目录 `<userData>/app-data/<appId>/` 下的文本文件（需权限 `storage:private`） */
  readPrivateFile(relativePath: string): Promise<string | null>
  /** 写入微应用专属沙箱目录 `<userData>/app-data/<appId>/` 下的文本文件（需权限 `storage:private`） */
  writePrivateFile(relativePath: string, content: string): Promise<void>
  /** 唤起系统文件或目录选择框（需权限 `dialog:open`） */
  pickPath(options?: RemotePickPathOptions): Promise<string | null>
  /** 使用系统默认浏览器打开 http/https 外链（需权限 `shell:open-external`） */
  openExternal(url: string): Promise<void>
}

/**
 * 宿主向微应用注入的统一通信、共享容器与受控 IPC 契约。
 * 微应用只依赖此接口，严禁反向 import `host-app` 源码或联邦模块。
 */
export interface RemoteHostContext {
  readonly appId: string
  /** 当前微应用是否处于宿主前台可见状态（切到其他微应用时为 false，可用于判断是否发送后台完成通知） */
  readonly isActive: Readonly<Ref<boolean>>
  readonly isSidebarCollapsed: Readonly<Ref<boolean>>
  /** 受控桌面原生 / Node.js 能力桥 */
  readonly ipc: RemoteIpcBridge
  /** 向宿主共享容器动态注册 Vue 组件（行为由组件自行定义）；返回清理函数 */
  registerSlotComponent(slot: ShellSlotName, component: Component): () => void
  /** 向宿主顶部/底部固定高度 Dock 栏注册常驻或应用级组件；返回清理函数 */
  registerDockWidget(widget: RemoteDockWidget): () => void
  /** 向宿主全局设置面板（SettingsPanel）动态注册设置页签；返回清理函数 */
  registerSettingsSection(section: RemoteSettingsSection): () => void
  /** 向同渲染进程插件与其他微应用暴露本微应用的能力实例（禁用/卸载/热更新时自动回收）；返回清理函数 */
  registerCapability<T>(capabilityId: string, instance: T): () => void
  /** 更新本微应用在左侧导航项上的角标（如运行中状态、工具调用提示、未读完成提醒，传 null 清除） */
  setNavBadge(badge: RemoteNavBadge | null): void
  /** 运行时动态覆写本微应用导航项的 label 或 icon */
  setNavMeta(patch: RemoteNavMetaPatch): void
  /** 注册激活/切离拦截等生命周期回调；返回清理函数 */
  registerLifecycle(hooks: RemoteLifecycleHooks): () => void
  /** 跨微应用跳转（返回 false 表示被当前应用拦截或目标不存在） */
  navigate(targetAppId: string, params?: Record<string, unknown>): Promise<boolean>
  /** 通过宿主统一 Toaster 发送通知 */
  notify(options: RemoteToastOptions): void
  /** 打开宿主全局设置面板 */
  openSettings(section?: string): void
}

/**
 * 使用 Symbol.for 确保跨 Module Federation chunk 与动态加载的微应用拿到同一个注入键。
 */
export const REMOTE_HOST_CONTEXT_KEY: InjectionKey<RemoteHostContext> = Symbol.for(
  '@kiriyama-agent/remote-sdk/host-context'
)

/** 供宿主应用在 RemoteBoundary / SidebarOutlet 外层提供上下文 */
export function provideRemoteHost(context: RemoteHostContext): void {
  provide(REMOTE_HOST_CONTEXT_KEY, context)
}

/**
 * 在微应用组件（App / Sidebar / NavActions）内获取宿主上下文。
 * 独立启动（standalone dev）时返回 null，方便微应用优雅降级运行。
 */
export function useRemoteHost(): RemoteHostContext | null {
  return inject(REMOTE_HOST_CONTEXT_KEY, null)
}

/** 要求必须在宿主容器内运行时使用；缺失上下文会抛出明确错误 */
export function useRequiredRemoteHost(): RemoteHostContext {
  const ctx = useRemoteHost()
  if (!ctx) {
    throw new Error('RemoteHostContext 不可用：当前组件未挂载在 Kiriyama Host 容器内。')
  }
  return ctx
}

const noop = () => undefined

function desktopOnlyRejected(method: string): Promise<never> {
  return Promise.reject(
    new Error(`受控 IPC 能力 "${method}" 仅在桌面端宿主环境可用（当前为独立/浏览器模式）。`)
  )
}

/**
 * 为微应用独立开发调试（standalone dev / 单元测试）提供的安全空实现上下文。
 */
export function createStandaloneHostContext(appId: string): RemoteHostContext {
  const isActive = ref(true)
  const isSidebarCollapsed = ref(false)
  const ipc: RemoteIpcBridge = {
    isAvailable: false,
    maf: createUnavailableMafBridge({
      code: 'maf_unavailable',
      message: '独立调试模式下没有 Agent 运行时（仅在桌面端宿主内可用）。',
    }),
    store: createUnavailableStoreBridge(appId),
    hasPermission: () => false,
    invokePluginTool: () => desktopOnlyRejected('invokePluginTool'),
    readPrivateFile: () => Promise.resolve(null),
    writePrivateFile: () => desktopOnlyRejected('writePrivateFile'),
    pickPath: () => Promise.resolve(null),
    openExternal: () => desktopOnlyRejected('openExternal'),
  }

  return {
    appId,
    isActive,
    isSidebarCollapsed,
    ipc,
    registerSlotComponent: () => noop,
    registerDockWidget: () => noop,
    registerSettingsSection: () => noop,
    registerCapability: (capabilityId, instance) =>
      registerRemoteCapability(appId, capabilityId, instance),
    setNavBadge: noop,
    setNavMeta: noop,
    registerLifecycle: () => noop,
    async navigate() {
      return false
    },
    notify(options) {
      console.info(`[remote-standalone:${appId}] ${options.title}`, options.description ?? '')
    },
    openSettings: noop,
  }
}
