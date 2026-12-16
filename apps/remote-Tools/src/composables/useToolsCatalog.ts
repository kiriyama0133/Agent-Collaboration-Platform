import { computed, onMounted, ref } from 'vue'
import { toaster } from '@agent/design-system'
import { fsPlugin } from '@agent/fs/plugin'
import { useI18n } from '@agent/locales'
import {
  hasDesktopBridge,
  type InstalledToolPluginDto,
  type PluginInstallResult,
  type PluginsBridge,
} from '@agent/platform'
import { snapdomPlugin } from '@agent/tool-snapdom'
import { registerWebSdkPlugins, syncInstalledPluginsToRegistry } from '@agent/tools'
import type { DefinedToolPlugin, PluginManifest } from '@kiriyama-agent/plugin-tool'
import { openPencilPlugin } from '../../../../tools/openpencil-plugin/index'

const BUILTIN_STORAGE_KEY = 'agent.sdkPlugins.state.v1'

export interface BuiltinPluginState {
  installed: boolean
  enabled: boolean
  config: Record<string, string | number | boolean>
}

export interface BuiltinPluginEntry {
  manifest: PluginManifest
  installed: boolean
  enabled: boolean
  config: Record<string, string | number | boolean>
  /** desktop: 落地磁盘并由 SQLite 管理；web: 浏览器内置注册 */
  source: 'desktop' | 'web'
}

/**
 * 遵循 @kiriyama-agent/plugin-tool 契约的统一插件目录（Web 模式下作为本地目录，Desktop 模式下由 SQLite 管理）
 */
const REGISTERED_SDK_PLUGINS: readonly DefinedToolPlugin[] = [
  fsPlugin,
  snapdomPlugin,
  openPencilPlugin,
]

registerWebSdkPlugins(REGISTERED_SDK_PLUGINS, () => loadBuiltinStates())

function getPluginsBridge(): PluginsBridge | null {
  if (!hasDesktopBridge()) return null
  const bridge = (window as { agentBridge?: { plugins?: PluginsBridge } }).agentBridge?.plugins
  return bridge ?? null
}

function defaultConfigOf(manifest: PluginManifest): Record<string, string | number | boolean> {
  const result: Record<string, string | number | boolean> = {}
  for (const field of manifest.config) {
    if (field.defaultValue !== undefined) {
      result[field.key] = field.defaultValue
    } else if (field.type === 'boolean') {
      result[field.key] = false
    } else if (field.type === 'number') {
      result[field.key] = 0
    } else {
      result[field.key] = ''
    }
  }
  return result
}

function loadBuiltinStates(): Record<string, BuiltinPluginState> {
  try {
    const raw = localStorage.getItem(BUILTIN_STORAGE_KEY)
    if (!raw) return {}
    const parsed = JSON.parse(raw) as unknown
    if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) {
      return parsed as Record<string, BuiltinPluginState>
    }
  } catch {
    // 忽略损坏的本地缓存
  }
  return {}
}

function saveBuiltinStates(states: Record<string, BuiltinPluginState>): void {
  try {
    localStorage.setItem(BUILTIN_STORAGE_KEY, JSON.stringify(states))
  } catch {
    // 隐私模式或配额受限时静默忽略
  }
}

export function useToolsCatalog() {
  const { t } = useI18n()
  const pluginsBridge = getPluginsBridge()
  const searchQuery = ref('')
  const desktopPlugins = ref<InstalledToolPluginDto[]>([])
  const builtinStates = ref<Record<string, BuiltinPluginState>>(loadBuiltinStates())
  const installingPlugin = ref(false)

  const keyword = computed(() => searchQuery.value.trim().toLowerCase())

  function matchesQuery(fields: Array<string | undefined | null>): boolean {
    if (!keyword.value) return true
    return fields.some((field) => field?.toLowerCase().includes(keyword.value))
  }

  const builtinPlugins = computed<BuiltinPluginEntry[]>(() => {
    const list: BuiltinPluginEntry[] = []
    const desktopIds = new Set<string>()

    for (const dto of desktopPlugins.value) {
      desktopIds.add(dto.id)
      const normalizedManifest: PluginManifest = {
        ...dto.manifest,
        platforms:
          dto.manifest.platforms && dto.manifest.platforms.length > 0
            ? dto.manifest.platforms
            : dto.manifest.runtime === 'node'
              ? ['desktop']
              : ['desktop', 'browser'],
        appIds:
          dto.manifest.appIds && dto.manifest.appIds.length > 0 ? dto.manifest.appIds : ['*'],
        dependencies: dto.manifest.dependencies ?? [],
        uiExtensions: (dto.manifest.uiExtensions ?? []).map((ext) => {
          const item: PluginManifest['uiExtensions'][number] = {
            id: ext.id,
            slot: ext.slot,
            order: typeof ext.order === 'number' ? ext.order : 0,
          }
          if (ext.file) item.file = ext.file
          if (ext.platforms) item.platforms = ext.platforms
          if (ext.appIds) item.appIds = ext.appIds
          return item
        }),
      }
      list.push({
        manifest: normalizedManifest,
        installed: true,
        enabled: dto.enabled,
        config: {
          ...defaultConfigOf(normalizedManifest),
          ...dto.config,
        },
        source: 'desktop',
      })
    }

    for (const plugin of REGISTERED_SDK_PLUGINS) {
      if (desktopIds.has(plugin.manifest.id)) continue
      const saved = builtinStates.value[plugin.manifest.id]
      const defaultInstalled = !pluginsBridge
      list.push({
        manifest: plugin.manifest,
        installed: saved ? saved.installed : defaultInstalled,
        enabled: saved ? saved.enabled : defaultInstalled,
        config: {
          ...defaultConfigOf(plugin.manifest),
          ...saved?.config,
        },
        source: 'web',
      })
    }

    return list
  })

  const installedBuiltin = computed(() =>
    builtinPlugins.value.filter(
      (entry) =>
        entry.installed &&
        matchesQuery([
          entry.manifest.id,
          entry.manifest.name,
          entry.manifest.description,
          entry.manifest.author,
          ...entry.manifest.tools.map((tool) => tool.name),
          ...entry.manifest.uiExtensions.map((ext) => `${ext.id} ${ext.slot}`),
        ])
    )
  )

  const availableBuiltin = computed(() =>
    builtinPlugins.value.filter(
      (entry) =>
        !entry.installed &&
        matchesQuery([
          entry.manifest.id,
          entry.manifest.name,
          entry.manifest.description,
          entry.manifest.author,
          ...entry.manifest.tools.map((tool) => tool.name),
          ...entry.manifest.uiExtensions.map((ext) => `${ext.id} ${ext.slot}`),
        ])
    )
  )

  async function refreshDesktopPlugins(): Promise<void> {
    if (!pluginsBridge) {
      await syncInstalledPluginsToRegistry()
      return
    }
    try {
      desktopPlugins.value = await pluginsBridge.list()
      await syncInstalledPluginsToRegistry()
    } catch {
      // 静默兜底，避免阻塞页面初始化
    }
  }

  function warnMissingDependencies(manifest: PluginManifest): boolean {
    const deps = manifest.dependencies ?? []
    if (deps.length === 0) return false

    const issues: string[] = []
    for (const dep of deps) {
      const target = builtinPlugins.value.find((item) => item.manifest.id === dep.id)
      const label = dep.name ? `${dep.name} (${dep.id})` : dep.id
      if (!target || !target.installed || !target.enabled) {
        issues.push(`请先安装并启用前置插件 ${label} · GUID: ${dep.guid}`)
      } else if (target.manifest.guid !== dep.guid) {
        issues.push(
          `前置插件 ${label} GUID 不匹配（期望 ${dep.guid}，当前 ${target.manifest.guid ?? '无'}）`
        )
      }
    }

    if (issues.length > 0) {
      toaster.warning({
        title: `插件「${manifest.name}」存在前置依赖提醒`,
        description: issues.join('；'),
      })
      return true
    }
    return false
  }

  function warnActiveDependents(targetId: string, actionLabel: string): void {
    const dependents = builtinPlugins.value.filter(
      (item) =>
        item.installed &&
        item.enabled &&
        item.manifest.id !== targetId &&
        item.manifest.dependencies.some((dep) => dep.id === targetId)
    )
    if (dependents.length === 0) return

    const names = dependents.map((item) => `${item.manifest.name} (${item.manifest.id})`).join('、')
    toaster.warning({
      title: `已${actionLabel}前置插件 ${targetId}`,
      description: `以下已启用插件依赖它并将暂停生效：${names}`,
    })
  }

  async function installDroppedFile(file: File): Promise<PluginInstallResult> {
    if (!pluginsBridge) {
      return { ok: false, error: t('tools.dropInstall.desktopOnly') }
    }

    const sourcePath = pluginsBridge.getPathForFile(file)
    if (!sourcePath) {
      return { ok: false, error: t('tools.dropInstall.noPath') }
    }

    installingPlugin.value = true
    try {
      const result = await pluginsBridge.installFromPath(sourcePath)
      if (result.ok) {
        await refreshDesktopPlugins()
        const installedEntry = builtinPlugins.value.find(
          (item) => item.manifest.id === result.plugin.id
        )
        if (installedEntry) {
          warnMissingDependencies(installedEntry.manifest)
        }
      }
      return result
    } catch (error) {
      const detail = error instanceof Error ? error.message : String(error)
      return { ok: false, error: detail }
    } finally {
      installingPlugin.value = false
    }
  }

  async function saveBuiltinPlugin(
    pluginId: string,
    config: Record<string, string | number | boolean>,
    installed = true
  ): Promise<void> {
    const targetEntry = builtinPlugins.value.find((item) => item.manifest.id === pluginId)
    if (installed && targetEntry) {
      warnMissingDependencies(targetEntry.manifest)
    }

    if (pluginsBridge && desktopPlugins.value.some((p) => p.id === pluginId)) {
      const updated = await pluginsBridge.updateConfig(pluginId, { ...config })
      if (updated) {
        await refreshDesktopPlugins()
        return
      }
    }

    const prev = builtinStates.value[pluginId]
    builtinStates.value = {
      ...builtinStates.value,
      [pluginId]: {
        installed,
        enabled: prev ? prev.enabled : true,
        config: { ...config },
      },
    }
    saveBuiltinStates(builtinStates.value)
    await syncInstalledPluginsToRegistry()
  }

  async function toggleBuiltinPlugin(pluginId: string): Promise<void> {
    const current = builtinPlugins.value.find((item) => item.manifest.id === pluginId)
    if (!current) return

    const nextEnabled = !current.enabled
    if (nextEnabled) {
      warnMissingDependencies(current.manifest)
    } else {
      warnActiveDependents(pluginId, '禁用')
    }

    if (pluginsBridge && current.source === 'desktop') {
      await pluginsBridge.setEnabled(pluginId, nextEnabled)
      await refreshDesktopPlugins()
      return
    }

    builtinStates.value = {
      ...builtinStates.value,
      [pluginId]: {
        installed: current.installed,
        enabled: nextEnabled,
        config: { ...current.config },
      },
    }
    saveBuiltinStates(builtinStates.value)
    await syncInstalledPluginsToRegistry()
  }

  async function uninstallBuiltinPlugin(
    pluginId: string
  ): Promise<{ ok: true } | { ok: false; error: string }> {
    const current = builtinPlugins.value.find((item) => item.manifest.id === pluginId)
    if (!current) {
      return { ok: false, error: '未找到该插件记录' }
    }

    warnActiveDependents(pluginId, '卸载')

    if (pluginsBridge && current.source === 'desktop') {
      try {
        const removed = await pluginsBridge.uninstall(pluginId)
        await refreshDesktopPlugins()
        if (!removed) {
          return { ok: false, error: '插件不存在或已被移除' }
        }
        return { ok: true }
      } catch (error) {
        const detail = error instanceof Error ? error.message : String(error)
        return { ok: false, error: detail }
      }
    }

    builtinStates.value = {
      ...builtinStates.value,
      [pluginId]: {
        installed: false,
        enabled: false,
        config: { ...current.config },
      },
    }
    saveBuiltinStates(builtinStates.value)
    await syncInstalledPluginsToRegistry()
    return { ok: true }
  }

  onMounted(() => {
    void refreshDesktopPlugins()
  })

  return {
    searchQuery,
    installingPlugin,
    installedBuiltin,
    availableBuiltin,
    refreshDesktopPlugins,
    installDroppedFile,
    saveBuiltinPlugin,
    toggleBuiltinPlugin,
    uninstallBuiltinPlugin,
  }
}
