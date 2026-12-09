import { computed, onMounted, onUnmounted, ref } from 'vue'
import {
  createConversationConnection,
  fetchMcpPlugins,
  HubConnectionTimeoutError,
  startHubConnection,
  type McpPluginDescriptorDto,
} from '@agent/api-client'
import { toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import {
  hasDesktopBridge,
  type InstalledToolPluginDto,
  type PackageSource,
  type PluginInstallResult,
  type PluginsBridge,
} from '@agent/platform'
import {
  parseMcpServerList,
  syncInstalledPluginsToRegistry,
  validateMcpServerConfig,
  type McpServerRecord,
  type McpTransportType,
} from '@agent/tools'
import type { DefinedToolPlugin, PluginManifest } from '@kiriyama-agent/tool-sdk'
import { snapdomPlugin } from '@agent/tool-snapdom'

/**
 * 宿主可以从设置面板直接导入插件（不必经过本页面的拖放）。
 * 那条路径装完之后会广播这个事件，这里收到就重新拉一次列表——
 * 否则两个入口看到的是同一份账本的两个版本。
 */
const PLUGINS_CHANGED_EVENT = 'agent:plugins-changed'

const MCP_STORAGE_KEY = 'agent.remote-tools.mcp-servers.v1'
const BUILTIN_STORAGE_KEY = 'agent.remote-tools.builtin-plugins.v1'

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
 * 遵循 @kiriyama-agent/tool-sdk 契约的自有插件目录（不含底层内置工具）
 */
const REGISTERED_SDK_PLUGINS: readonly DefinedToolPlugin[] = [snapdomPlugin]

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

function loadStoredMcpServers(): McpServerRecord[] {
  try {
    const raw = localStorage.getItem(MCP_STORAGE_KEY)
    if (!raw) return []
    return parseMcpServerList(JSON.parse(raw))
  } catch {
    return []
  }
}

function saveStoredMcpServers(list: McpServerRecord[]): void {
  try {
    localStorage.setItem(MCP_STORAGE_KEY, JSON.stringify(list))
  } catch {
    // 隐私模式或配额受限时静默忽略
  }
}

export interface UpsertMcpPayload {
  id?: string
  pluginId?: string
  name: string
  transportType: McpTransportType
  endpointOrCommand: string
  configValues: Record<string, string>
  description?: string
}

export function useToolsCatalog() {
  const { t } = useI18n()
  const pluginsBridge = getPluginsBridge()
  const searchQuery = ref('')
  const desktopPlugins = ref<InstalledToolPluginDto[]>([])
  const builtinStates = ref<Record<string, BuiltinPluginState>>(loadBuiltinStates())
  const installedMcp = ref<McpServerRecord[]>(loadStoredMcpServers())
  /** 后端 MCP 插件完全通过 SignalR 实时获取，前端不做任何硬编码 */
  const availablePlugins = ref<McpPluginDescriptorDto[]>([])
  const loadingPlugins = ref(false)
  const installingPlugin = ref(false)

  const keyword = computed(() => searchQuery.value.trim().toLowerCase())

  function matchesQuery(fields: Array<string | undefined | null>): boolean {
    if (!keyword.value) return true
    return fields.some((field) => field?.toLowerCase().includes(keyword.value))
  }

  const builtinPlugins = computed<BuiltinPluginEntry[]>(() => {
    const list: BuiltinPluginEntry[] = []
    const desktopIds = new Set<string>()

    // 桌面端：SQLite tool_plugins 表为已安装插件的权威来源
    for (const dto of desktopPlugins.value) {
      desktopIds.add(dto.id)
      const normalizedManifest: PluginManifest = {
        ...dto.manifest,
        platforms:
          dto.manifest.platforms && dto.manifest.platforms.length > 0
            ? dto.manifest.platforms
            : dto.manifest.runtime === 'native'
              ? ['desktop']
              : ['desktop', 'browser'],
        appIds:
          dto.manifest.appIds && dto.manifest.appIds.length > 0 ? dto.manifest.appIds : ['*'],
        dependencies: dto.manifest.dependencies ?? [],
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
      // 桌面端默认不预装，等待用户通过拖拽安装到 SQLite；浏览器端维持本地状态
      const defaultInstalled = !pluginsBridge
      list.push({
        manifest: plugin.manifest,
        installed: saved ? saved.installed : defaultInstalled,
        enabled: saved ? saved.enabled : true,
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
        ])
    )
  )

  const filteredInstalledMcp = computed(() =>
    installedMcp.value.filter((item) =>
      matchesQuery([item.name, item.description, item.endpointOrCommand, item.pluginId, item.transportType])
    )
  )

  const filteredAvailablePlugins = computed(() =>
    availablePlugins.value.filter((plugin) =>
      matchesQuery([plugin.id, plugin.displayName, plugin.description, plugin.defaultEndpoint])
    )
  )

  function describeLoadError(error: unknown): string {
    if (error instanceof HubConnectionTimeoutError) {
      return t('tools.errors.timeout')
    }
    const raw = error instanceof Error ? error.message : String(error)
    if (/failed to fetch|negotiation|networkerror|err_connection|econnrefused/i.test(raw)) {
      return t('tools.errors.serverUnreachable')
    }
    return t('tools.errors.serverUnreachable')
  }

  async function refreshDesktopPlugins(): Promise<void> {
    if (!pluginsBridge) return
    try {
      desktopPlugins.value = await pluginsBridge.list()
      await syncInstalledPluginsToRegistry()
    } catch {
      // 静默兜底，避免阻塞页面初始化
    }
  }

  async function refreshBackendPlugins(): Promise<void> {
    loadingPlugins.value = true
    const connection = createConversationConnection()
    try {
      await startHubConnection(connection)
      availablePlugins.value = await fetchMcpPlugins(connection)
    } catch (error) {
      availablePlugins.value = []
      toaster.error({
        title: t('tools.errors.loadPluginsFailed'),
        description: describeLoadError(error),
      })
    } finally {
      loadingPlugins.value = false
      void connection.stop().catch(() => undefined)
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

  async function installDroppedPackage(source: PackageSource): Promise<PluginInstallResult> {
    if (!pluginsBridge) {
      return { ok: false, error: t('tools.dropInstall.desktopOnly') }
    }

    installingPlugin.value = true
    try {
      const result =
        source.kind === 'path'
          ? await pluginsBridge.installFromPath(source.path)
          : await pluginsBridge.installFromUpload(source.upload)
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
    return { ok: true }
  }

  function upsertMcpServer(
    payload: UpsertMcpPayload
  ): { ok: true; record: McpServerRecord } | { ok: false; error: string } {
    const validated = validateMcpServerConfig({
      name: payload.name,
      transportType: payload.transportType,
      endpointOrCommand: payload.endpointOrCommand,
      configValues: payload.configValues,
    })

    if (!validated.success) {
      return {
        ok: false,
        error: validated.error.issues[0]?.message ?? 'Invalid MCP configuration',
      }
    }

    const now = Date.now()
    const record: McpServerRecord = {
      id: payload.id ?? crypto.randomUUID(),
      pluginId: payload.pluginId,
      enabled: true,
      description: payload.description,
      updatedAt: now,
      ...validated.data,
    }

    const index = installedMcp.value.findIndex((item) => item.id === record.id)
    if (index >= 0) {
      installedMcp.value = installedMcp.value.map((item, i) => (i === index ? record : item))
    } else {
      installedMcp.value = [record, ...installedMcp.value]
    }

    saveStoredMcpServers(installedMcp.value)
    return { ok: true, record }
  }

  function toggleMcpServer(id: string): void {
    const next: McpServerRecord[] = []
    for (const item of installedMcp.value) {
      if (item.id === id) {
        next.push({ ...item, enabled: !item.enabled, updatedAt: Date.now() })
      } else {
        next.push(item)
      }
    }
    installedMcp.value = next
    saveStoredMcpServers(installedMcp.value)
  }

  function removeMcpServer(id: string): boolean {
    const before = installedMcp.value.length
    installedMcp.value = installedMcp.value.filter((item) => item.id !== id)
    if (installedMcp.value.length === before) return false
    saveStoredMcpServers(installedMcp.value)
    return true
  }

  function handlePluginsChanged(): void {
    void refreshDesktopPlugins()
  }

  onMounted(() => {
    void refreshDesktopPlugins()
    window.addEventListener(PLUGINS_CHANGED_EVENT, handlePluginsChanged)
  })

  onUnmounted(() => {
    window.removeEventListener(PLUGINS_CHANGED_EVENT, handlePluginsChanged)
  })

  return {
    searchQuery,
    loadingPlugins,
    installingPlugin,
    installedBuiltin,
    availableBuiltin,
    installedMcp: filteredInstalledMcp,
    availablePlugins: filteredAvailablePlugins,
    refreshDesktopPlugins,
    refreshBackendPlugins,
    installDroppedPackage,
    saveBuiltinPlugin,
    toggleBuiltinPlugin,
    uninstallBuiltinPlugin,
    upsertMcpServer,
    toggleMcpServer,
    removeMcpServer,
  }
}
