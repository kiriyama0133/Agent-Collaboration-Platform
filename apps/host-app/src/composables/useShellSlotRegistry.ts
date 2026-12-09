import { computed, reactive, shallowRef, type Component, type Ref } from 'vue'
import { toaster } from '@agent/design-system'
import {
  detectRuntime,
  hasDesktopBridge,
  type InstalledRemoteAppDto,
  type PluginsBridge,
  type RemoteAppsBridge,
} from '@agent/platform'
import {
  disposeRemoteStores,
  type DockRegion,
  type RemoteAppPermission,
  type RemoteCapabilities,
  type RemoteDockWidget,
  type RemoteHostContext,
  type RemoteIpcBridge,
  type RemoteLifecycleHooks,
  type RemoteNavMetaPatch,
  type RemoteSettingsSection,
  type ShellSlotName,
} from '@kiriyama-agent/remote-sdk'

export interface RegisteredSettingsSectionEntry extends RemoteSettingsSection {
  appId: string
  tabId: string
}

export interface RegisteredDockWidgetEntry extends RemoteDockWidget {
  appId: string
  widgetKey: string
}

interface AppContributionState {
  slots: Partial<Record<ShellSlotName, Component>>
  dockWidgets: Map<string, RemoteDockWidget>
  settings: Map<string, RemoteSettingsSection>
  badge: string | number | null
  meta: RemoteNavMetaPatch
  lifecycles: Set<RemoteLifecycleHooks>
}

interface HostShellBridgeOptions {
  isSidebarCollapsed: Readonly<Ref<boolean>>
  navigate: (targetAppId: string, params?: Record<string, unknown>, sourceAppId?: string) => Promise<boolean>
  openSettings: (section?: string) => void
  getInstalledApp: (appId: string) => InstalledRemoteAppDto | undefined
}

function getDesktopBridges(): { remoteApps?: RemoteAppsBridge; plugins?: PluginsBridge } {
  if (!hasDesktopBridge()) return {}
  const bridge = (
    window as { agentBridge?: { remoteApps?: RemoteAppsBridge; plugins?: PluginsBridge } }
  ).agentBridge
  return bridge ?? {}
}

/**
 * 把 `@agent/platform` 的运行时判定转成微应用可见的能力集。
 *
 * 这两套类型刻意不合并：`RuntimeCapabilities` 描述「前端该怎么表现」（要不要刷新按钮、
 * 工作区怎么导出），`RemoteCapabilities` 描述「微应用被允许做什么」，后者是受控契约，
 * 不能跟着前者的字段增删漂移。
 *
 * `nativePluginHost` 优先读宿主自述的 `hostInfo`，没有才回落推断——因为「有桌面桥」
 * 不必然意味着「这个壳能跑原生插件」。
 */
function detectRemoteCapabilities(): RemoteCapabilities {
  const info = detectRuntime()
  const bridge = (
    window as {
      agentBridge?: {
        resolveLocalPath?: unknown
        hostInfo?: { nativePluginHost?: 'dotnet' | null }
      }
    }
  ).agentBridge

  const declared = bridge?.hostInfo?.nativePluginHost

  return {
    storage: info.capabilities.storage,
    shell: info.capabilities.shell,
    dropPath: typeof bridge?.resolveLocalPath === 'function',
    nativePluginHost: declared ?? (hasDesktopBridge() ? 'dotnet' : null),
    privateStorageQuota: null,
  }
}

export function useShellSlotRegistry(options: HostShellBridgeOptions) {
  const contributions = reactive<Record<string, AppContributionState>>({})
  const slotVersion = shallowRef(0)

  function ensureState(appId: string): AppContributionState {
    if (!contributions[appId]) {
      contributions[appId] = {
        slots: {},
        dockWidgets: new Map(),
        settings: new Map(),
        badge: null,
        meta: {},
        lifecycles: new Set(),
      }
    }
    return contributions[appId]
  }

  function buildIpcBridge(appId: string): RemoteIpcBridge {
    const checkPermission = (permission: RemoteAppPermission): boolean => {
      const installed = options.getInstalledApp(appId)
      if (!installed) return false
      return installed.manifest.permissions.includes(permission)
    }

    return {
      get isAvailable() {
        return Boolean(getDesktopBridges().remoteApps)
      },
      hasPermission: checkPermission,
      async invokePluginTool(pluginId, toolName, args = {}, workspaceDir) {
        if (!checkPermission('plugin:invoke')) {
          throw new Error(`微应用 "${appId}" 未获授权 "plugin:invoke"`)
        }
        const installed = options.getInstalledApp(appId)
        const allowed = installed?.manifest.dependencies.some((dep) => dep.id === pluginId)
        if (!allowed) {
          throw new Error(`微应用 "${appId}" 未在 dependencies 中声明前置插件 "${pluginId}"`)
        }
        const { plugins } = getDesktopBridges()
        if (!plugins?.invokeTool) {
          throw new Error('当前环境不支持桌面端主进程插件执行')
        }
        return plugins.invokeTool(pluginId, toolName, args, workspaceDir)
      },
      async readPrivateFile(relativePath) {
        const { remoteApps } = getDesktopBridges()
        if (!remoteApps) return null
        return remoteApps.readPrivateFile(appId, relativePath)
      },
      async writePrivateFile(relativePath, content) {
        const { remoteApps } = getDesktopBridges()
        if (!remoteApps) throw new Error('私有存储仅在桌面端可用')
        await remoteApps.writePrivateFile(appId, relativePath, content)
      },
      async pickPath(pickOptions) {
        const { remoteApps } = getDesktopBridges()
        if (!remoteApps) return null
        return remoteApps.pickPath(appId, pickOptions)
      },
      async openExternal(url) {
        const { remoteApps } = getDesktopBridges()
        if (!remoteApps) throw new Error('外链打开仅在桌面端可用')
        await remoteApps.openExternal(appId, url)
      },
    }
  }

  const contextCache = new Map<string, RemoteHostContext>()

  function getHostContext(appId: string): RemoteHostContext {
    const cached = contextCache.get(appId)
    if (cached) return cached

    const context: RemoteHostContext = {
      appId,
      isSidebarCollapsed: options.isSidebarCollapsed,
      capabilities: detectRemoteCapabilities(),
      ipc: buildIpcBridge(appId),
      registerSlotComponent(slot, component) {
        const state = ensureState(appId)
        state.slots[slot] = component
        slotVersion.value += 1
        return () => {
          if (state.slots[slot] === component) {
            delete state.slots[slot]
            slotVersion.value += 1
          }
        }
      },
      registerDockWidget(widget) {
        const state = ensureState(appId)
        state.dockWidgets.set(widget.id, widget)
        slotVersion.value += 1
        return () => {
          if (state.dockWidgets.get(widget.id) === widget) {
            state.dockWidgets.delete(widget.id)
            slotVersion.value += 1
          }
        }
      },
      registerSettingsSection(section) {
        const state = ensureState(appId)
        state.settings.set(section.id, section)
        slotVersion.value += 1
        return () => {
          if (state.settings.get(section.id) === section) {
            state.settings.delete(section.id)
            slotVersion.value += 1
          }
        }
      },
      setNavBadge(badge) {
        ensureState(appId).badge = badge
      },
      setNavMeta(patch) {
        const state = ensureState(appId)
        state.meta = { ...state.meta, ...patch }
      },
      registerLifecycle(hooks) {
        const state = ensureState(appId)
        state.lifecycles.add(hooks)
        return () => {
          state.lifecycles.delete(hooks)
        }
      },
      navigate: (targetAppId, params) => options.navigate(targetAppId, params, appId),
      notify(toastOptions) {
        const payload = {
          title: toastOptions.title,
          description: toastOptions.description,
        }
        if (toastOptions.type === 'error') toaster.error(payload)
        else if (toastOptions.type === 'warning') toaster.warning(payload)
        else if (toastOptions.type === 'success') toaster.success(payload)
        else toaster.info(payload)
      },
      openSettings: options.openSettings,
    }

    contextCache.set(appId, context)
    return context
  }

  async function canDeactivate(appId: string, nextAppId: string): Promise<boolean> {
    const state = contributions[appId]
    if (!state || state.lifecycles.size === 0) return true
    const checks = await Promise.all(
      Array.from(state.lifecycles).map((hooks) =>
        hooks.onBeforeDeactivate ? hooks.onBeforeDeactivate(nextAppId) : true
      )
    )
    return checks.every((allowed) => allowed !== false)
  }

  async function notifyActivate(
    appId: string,
    payload: { params?: Record<string, unknown>; sourceAppId?: string }
  ): Promise<void> {
    const state = contributions[appId]
    if (!state || state.lifecycles.size === 0) return
    await Promise.all(
      Array.from(state.lifecycles).map((hooks) => hooks.onActivate?.(payload))
    )
  }

  function disposeApp(appId: string): void {
    delete contributions[appId]
    contextCache.delete(appId)
    disposeRemoteStores(appId)
    slotVersion.value += 1
  }

  function getSlotComponent(appId: string, slot: ShellSlotName): Component | undefined {
    void slotVersion.value
    return contributions[appId]?.slots[slot]
  }

  function getNavBadge(appId: string): string | number | null {
    return contributions[appId]?.badge ?? null
  }

  function getNavMetaOverride(appId: string): RemoteNavMetaPatch {
    return contributions[appId]?.meta ?? {}
  }

  const activeSlotTick = computed(() => slotVersion.value)

  const registeredSettingsSections = computed<RegisteredSettingsSectionEntry[]>(() => {
    void slotVersion.value
    const list: RegisteredSettingsSectionEntry[] = []
    for (const [appId, state] of Object.entries(contributions)) {
      for (const section of state.settings.values()) {
        list.push({
          ...section,
          appId,
          tabId: `remote:${appId}:${section.id}`,
        })
      }
    }
    return list.toSorted((a, b) => (a.order ?? 100) - (b.order ?? 100))
  })

  const registeredDockWidgets = computed<RegisteredDockWidgetEntry[]>(() => {
    void slotVersion.value
    const list: RegisteredDockWidgetEntry[] = []
    for (const [appId, state] of Object.entries(contributions)) {
      for (const widget of state.dockWidgets.values()) {
        list.push({
          ...widget,
          appId,
          widgetKey: `dock:${appId}:${widget.id}`,
        })
      }
    }
    return list.toSorted((a, b) => (a.order ?? 100) - (b.order ?? 100))
  })

  function getDockWidgetsByRegion(
    region: DockRegion,
    currentActiveAppId: string
  ): RegisteredDockWidgetEntry[] {
    return registeredDockWidgets.value.filter(
      (w) =>
        w.region === region &&
        ((w.scope ?? 'global') === 'global' || w.appId === currentActiveAppId)
    )
  }

  return {
    activeSlotTick,
    registeredSettingsSections,
    registeredDockWidgets,
    getDockWidgetsByRegion,
    getHostContext,
    getSlotComponent,
    getNavBadge,
    getNavMetaOverride,
    canDeactivate,
    notifyActivate,
    disposeApp,
  }
}
