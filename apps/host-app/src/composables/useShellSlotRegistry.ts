import { computed, reactive, shallowRef, type Component, type Ref } from 'vue'
import { toaster } from '@agent/design-system'
import {
  claimHostBridge,
  createBoundStoreBridge,
  createMafBridge,
  createUnavailableMafBridge,
  hasDesktopBridge,
  type BoundStoreTransport,
  type HostPrivilegedBridge,
  type InstalledRemoteAppDto,
  type MafBridge,
  type StoreQueryRequest,
} from '@agent/platform'
import {
  disposeRemoteCapabilities,
  disposeRemoteStores,
  registerRemoteCapability,
  type DockRegion,
  type RemoteAppPermission,
  type RemoteDockWidget,
  type RemoteHostContext,
  type RemoteIpcBridge,
  type RemoteLifecycleHooks,
  type RemoteNavBadge,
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
  badge: RemoteNavBadge | null
  meta: RemoteNavMetaPatch
  lifecycles: Set<RemoteLifecycleHooks>
}

interface HostShellBridgeOptions {
  activeAppId: Readonly<Ref<string>>
  isSidebarCollapsed: Readonly<Ref<boolean>>
  navigate: (targetAppId: string, params?: Record<string, unknown>, sourceAppId?: string) => Promise<boolean>
  openSettings: (section?: string) => void
  getInstalledApp: (appId: string) => InstalledRemoteAppDto | undefined
}

function getPrivilegedBridge(): HostPrivilegedBridge | null {
  if (!hasDesktopBridge()) return null
  return claimHostBridge()
}

/** 将 appId 封入闭包，微应用只能访问自己的 <appId>.db */
function buildStoreBridge(appId: string) {
  const raw = getPrivilegedBridge()?.store
  if (!raw) return createBoundStoreBridge(appId, unavailableTransport)

  return createBoundStoreBridge(appId, {
    query: (id: string, request: StoreQueryRequest) => raw.query(id, request),
    batch: (id: string, items: readonly StoreQueryRequest[]) => raw.batch(id, items),
    migrate: (id: string, statements: readonly string[]) => raw.migrate(id, statements),
  })
}

/** 将 appId 封入闭包并校验 native:invoke 权限，每个微应用只能调用自己包内的原生模块 */
function buildMafBridge(appId: string, checkPermission: (perm: RemoteAppPermission) => boolean): MafBridge {
  const privileged = getPrivilegedBridge()
  if (!privileged) return createUnavailableMafBridge()

  return createMafBridge(async (method, payloadJson) => {
    if (!checkPermission('native:invoke')) {
      return JSON.stringify({
        ok: false,
        error: { code: 'permission_denied', message: `微应用 "${appId}" 未声明 native:invoke 权限` },
      })
    }
    return privileged.invokeNative(appId, method, payloadJson)
  })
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
        return Boolean(getPrivilegedBridge())
      },
      maf: buildMafBridge(appId, checkPermission),
      store: buildStoreBridge(appId),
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
        const privileged = getPrivilegedBridge()
        if (!privileged) {
          throw new Error('当前环境不支持桌面端插件执行')
        }
        return privileged.invokePluginTool(pluginId, toolName, args, workspaceDir)
      },
      async readPrivateFile(relativePath) {
        const privileged = getPrivilegedBridge()
        if (!privileged) return null
        return privileged.remoteAppPrivate.readPrivateFile(appId, relativePath)
      },
      async writePrivateFile(relativePath, content) {
        const privileged = getPrivilegedBridge()
        if (!privileged) throw new Error('私有存储仅在桌面端可用')
        await privileged.remoteAppPrivate.writePrivateFile(appId, relativePath, content)
      },
      async pickPath(pickOptions) {
        const privileged = getPrivilegedBridge()
        if (!privileged) return null
        return privileged.remoteAppPrivate.pickPath(appId, pickOptions)
      },
      async openExternal(url) {
        const privileged = getPrivilegedBridge()
        if (!privileged) throw new Error('外链打开仅在桌面端可用')
        await privileged.remoteAppPrivate.openExternal(appId, url)
      },
    }
  }

  const contextCache = new Map<string, RemoteHostContext>()

  function getHostContext(appId: string): RemoteHostContext {
    const cached = contextCache.get(appId)
    if (cached) return cached

    const context: RemoteHostContext = {
      appId,
      isActive: computed(() => options.activeAppId.value === appId),
      isSidebarCollapsed: options.isSidebarCollapsed,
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
      registerCapability(capabilityId, instance) {
        return registerRemoteCapability(appId, capabilityId, instance)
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
        toaster.create({
          type: toastOptions.type ?? 'info',
          title: toastOptions.title,
          description: toastOptions.description,
          action: toastOptions.action,
        })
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
    disposeRemoteCapabilities(appId)
    disposeRemoteStores(appId)
    slotVersion.value += 1
  }

  function getSlotComponent(appId: string, slot: ShellSlotName): Component | undefined {
    void slotVersion.value
    return contributions[appId]?.slots[slot]
  }

  function getNavBadge(appId: string): RemoteNavBadge | null {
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

/** 纯浏览器：所有调用回 `store_unavailable`，微应用不需要先判平台 */
const unavailableTransport: BoundStoreTransport = {
  query: async () => storeUnavailable(),
  batch: async () => storeUnavailable(),
  migrate: async () => storeUnavailable(),
}

function storeUnavailable() {
  return {
    ok: false as const,
    error: { code: 'store_unavailable', message: '当前环境没有桌面数据库' },
  }
}
