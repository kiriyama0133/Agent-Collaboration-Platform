import { computed, onMounted, ref } from 'vue'
import { toaster } from '@agent/design-system'
import {
  hasDesktopBridge,
  type InstalledRemoteAppDto,
  type RemoteAppInstallResult,
  type RemoteAppRegistryItemDto,
  type RemoteAppsBridge,
} from '@agent/platform'
import type { BuiltinPluginEntry } from './useToolsCatalog'

const REMOTE_APPS_CHANGED_EVENT = 'agent:remote-apps-changed'

function getRemoteAppsBridge(): RemoteAppsBridge | null {
  if (!hasDesktopBridge()) return null
  return (window as { agentBridge?: { remoteApps?: RemoteAppsBridge } }).agentBridge?.remoteApps ?? null
}

function notifyHostRemoteAppsChanged(): void {
  window.dispatchEvent(new CustomEvent(REMOTE_APPS_CHANGED_EVENT))
}

export function useRemoteAppsCatalog(
  getBuiltinPlugins: () => readonly BuiltinPluginEntry[],
  searchQuery: { value: string }
) {
  const remoteAppsBridge = getRemoteAppsBridge()
  const installedRemoteApps = ref<InstalledRemoteAppDto[]>([])
  const registryItems = ref<RemoteAppRegistryItemDto[]>([])
  const loadingRemoteApps = ref(false)
  const checkingUpdates = ref(false)

  const filteredRemoteApps = computed(() => {
    const q = searchQuery.value.trim().toLowerCase()
    if (!q) return installedRemoteApps.value
    return installedRemoteApps.value.filter((item) =>
      [item.id, item.guid, item.manifest.name, item.manifest.description, item.activeVersion]
        .join(' ')
        .toLowerCase()
        .includes(q)
    )
  })

  function warnMissingPluginDeps(app: InstalledRemoteAppDto): void {
    const deps = app.manifest.dependencies ?? []
    if (deps.length === 0) return

    const plugins = getBuiltinPlugins()
    const issues: string[] = []
    for (const dep of deps) {
      const target = plugins.find((p) => p.manifest.id === dep.id)
      const label = dep.name ? `${dep.name} (${dep.id})` : dep.id
      if (!target || !target.installed || !target.enabled) {
        issues.push(`请先安装并启用前置工具插件 ${label} · GUID: ${dep.guid}`)
      } else if (target.manifest.guid !== dep.guid) {
        issues.push(
          `前置工具插件 ${label} GUID 不匹配（期望 ${dep.guid}，当前 ${target.manifest.guid ?? '无'}）`
        )
      }
    }

    if (issues.length > 0) {
      toaster.warning({
        title: `微应用「${app.manifest.name}」存在前置插件依赖`,
        description: issues.join('；'),
      })
    }
  }

  async function refreshRemoteApps(): Promise<void> {
    if (!remoteAppsBridge) return
    loadingRemoteApps.value = true
    try {
      installedRemoteApps.value = await remoteAppsBridge.list()
    } finally {
      loadingRemoteApps.value = false
    }
  }

  async function installDroppedRemoteApp(file: File): Promise<RemoteAppInstallResult> {
    if (!remoteAppsBridge) {
      return { ok: false, error: '动态微应用安装仅支持桌面端。' }
    }
    const sourcePath = remoteAppsBridge.getPathForFile(file)
    if (!sourcePath) {
      return { ok: false, error: '未获取到拖入文件的本地路径。' }
    }
    const result = await remoteAppsBridge.installFromPath(sourcePath)
    if (result.ok) {
      await refreshRemoteApps()
      notifyHostRemoteAppsChanged()
      warnMissingPluginDeps(result.app)
    }
    return result
  }

  async function installRemoteAppFromUrl(
    downloadUrl: string,
    expectedSha256?: string
  ): Promise<RemoteAppInstallResult> {
    if (!remoteAppsBridge) {
      return { ok: false, error: 'OTA 在线安装仅支持桌面端。' }
    }
    const result = await remoteAppsBridge.installFromUrl(downloadUrl, expectedSha256)
    if (result.ok) {
      await refreshRemoteApps()
      notifyHostRemoteAppsChanged()
      warnMissingPluginDeps(result.app)
    }
    return result
  }

  async function toggleRemoteApp(appId: string): Promise<void> {
    if (!remoteAppsBridge) return
    const current = installedRemoteApps.value.find((item) => item.id === appId)
    if (!current) return
    const updated = await remoteAppsBridge.setEnabled(appId, !current.enabled)
    await refreshRemoteApps()
    notifyHostRemoteAppsChanged()
    if (updated?.enabled) {
      warnMissingPluginDeps(updated)
    }
  }

  async function rollbackRemoteApp(appId: string): Promise<RemoteAppInstallResult> {
    if (!remoteAppsBridge) {
      return { ok: false, error: '回滚仅支持桌面端。' }
    }
    const result = await remoteAppsBridge.rollback(appId)
    if (result.ok) {
      await refreshRemoteApps()
      notifyHostRemoteAppsChanged()
    }
    return result
  }

  async function uninstallRemoteApp(appId: string): Promise<boolean> {
    if (!remoteAppsBridge) return false
    const removed = await remoteAppsBridge.uninstall(appId)
    if (removed) {
      await refreshRemoteApps()
      notifyHostRemoteAppsChanged()
    }
    return removed
  }

  async function readRemoteAppReadme(appId: string): Promise<string | null> {
    if (!remoteAppsBridge) return null
    return remoteAppsBridge.readReadme(appId)
  }

  async function checkRegistryUpdates(registryUrl: string): Promise<void> {
    if (!remoteAppsBridge || !registryUrl.trim()) return
    checkingUpdates.value = true
    try {
      registryItems.value = await remoteAppsBridge.checkUpdates(registryUrl.trim())
    } finally {
      checkingUpdates.value = false
    }
  }

  onMounted(() => {
    void refreshRemoteApps()
  })

  return {
    hasRemoteAppsBridge: Boolean(remoteAppsBridge),
    installedRemoteApps,
    filteredRemoteApps,
    registryItems,
    loadingRemoteApps,
    checkingUpdates,
    refreshRemoteApps,
    installDroppedRemoteApp,
    installRemoteAppFromUrl,
    toggleRemoteApp,
    rollbackRemoteApp,
    uninstallRemoteApp,
    readRemoteAppReadme,
    checkRegistryUpdates,
  }
}
