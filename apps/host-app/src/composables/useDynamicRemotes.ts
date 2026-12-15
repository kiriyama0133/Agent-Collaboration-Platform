import { onMounted, onUnmounted, ref, type Component } from 'vue'
import { loadRemote, registerRemotes } from '@module-federation/runtime'
import {
  hasDesktopBridge,
  type InstalledRemoteAppDto,
  type RemoteAppsBridge,
} from '@agent/platform'

export const REMOTE_APPS_CHANGED_EVENT = 'agent:remote-apps-changed'

function getRemoteAppsBridge(): RemoteAppsBridge | null {
  if (!hasDesktopBridge()) return null
  return (window as { agentBridge?: { remoteApps?: RemoteAppsBridge } }).agentBridge?.remoteApps ?? null
}

function normalizeExposeRequest(federationName: string, exposePath: string): string {
  const clean = exposePath.replace(/^\.\//, '')
  return `${federationName}/${clean}`
}

async function loadExposedComponent(
  app: InstalledRemoteAppDto,
  exposePath: string
): Promise<{ default: Component }> {
  const request = normalizeExposeRequest(app.federationName, exposePath)
  const loaded = (await loadRemote(request)) as { default?: Component } | Component | null
  if (!loaded) {
    throw new Error(`无法加载微应用 "${app.manifest.name}" 的模块 ${request}`)
  }
  const comp =
    typeof loaded === 'object' && 'default' in loaded && loaded.default
      ? loaded.default
      : (loaded as Component)
  return { default: comp }
}

export function useDynamicRemotes(onAppDisposed?: (appId: string) => void) {
  const installedApps = ref<InstalledRemoteAppDto[]>([])
  const loading = ref(false)
  const registeredSignatures = new Map<string, string>()

  async function refresh(): Promise<void> {
    const bridge = getRemoteAppsBridge()
    if (!bridge) {
      installedApps.value = []
      return
    }

    loading.value = true
    try {
      const list = await bridge.list()

      const enabled = list.filter((item) => item.enabled && item.manifest.platforms.includes('desktop'))
      const nextIds = new Set(enabled.map((item) => item.id))

      for (const prevId of Array.from(registeredSignatures.keys())) {
        if (!nextIds.has(prevId)) {
          registeredSignatures.delete(prevId)
          onAppDisposed?.(prevId)
        }
      }

      const toRegister = enabled.filter((item) => {
        const sig = `${item.activeVersion}:${item.manifest.sha256 ?? ''}:${item.updatedAt}:${item.entryPath}`
        const changed = registeredSignatures.get(item.id) !== sig
        if (changed) {
          if (registeredSignatures.has(item.id)) {
            onAppDisposed?.(item.id)
          }
          registeredSignatures.set(item.id, sig)
        }
        return changed
      })

      // 必须先向 @module-federation/runtime 注册远端，再更新响应式列表，
      // 防止静态常驻 dockWidgets 在 registerRemotes 完成前就触发 loadRemote 失败
      if (toRegister.length > 0) {
        registerRemotes(
          toRegister.map((item) => ({
            name: item.federationName,
            entry: item.entryPath,
            type: 'module',
          })),
          { force: true }
        )
      }

      installedApps.value = list
    } finally {
      loading.value = false
    }
  }

  async function rollbackApp(appId: string): Promise<boolean> {
    const bridge = getRemoteAppsBridge()
    if (!bridge) return false
    const result = await bridge.rollback(appId)
    if (result.ok) {
      await refresh()
      window.dispatchEvent(new CustomEvent(REMOTE_APPS_CHANGED_EVENT))
      return true
    }
    return false
  }

  function handleExternalChange(): void {
    void refresh()
  }

  onMounted(() => {
    void refresh()
    window.addEventListener(REMOTE_APPS_CHANGED_EVENT, handleExternalChange)
  })

  onUnmounted(() => {
    window.removeEventListener(REMOTE_APPS_CHANGED_EVENT, handleExternalChange)
  })

  return {
    installedApps,
    loading,
    refresh,
    loadExposedComponent,
    rollbackApp,
  }
}
