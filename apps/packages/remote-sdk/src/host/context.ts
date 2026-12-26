import { inject, provide, ref } from 'vue'
import { createUnavailableMafBridge, createUnavailableStoreBridge } from '@agent/platform'
import { registerRemoteCapability } from '../capabilities/registry'
import { REMOTE_HOST_CONTEXT_KEY } from '../contracts/host'
import type { RemoteHostContext, RemoteIpcBridge } from '../interfaces/host'

/** 供宿主应用在 RemoteBoundary / SidebarOutlet 外层提供上下文 */
export function provideRemoteHost(context: RemoteHostContext): void {
  provide(REMOTE_HOST_CONTEXT_KEY, context)
}

/** 在微应用组件内获取宿主上下文；独立启动时返回 null */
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

/** 为微应用独立开发调试（standalone dev / 单元测试）提供的安全空实现上下文 */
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
