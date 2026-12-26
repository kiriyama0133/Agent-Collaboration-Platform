import {
  getCapability,
  type AnyDefinedUiExtension,
  type DefinedToolPlugin,
} from '@kiriyama-agent/plugin-tool'
import {
  createStaticToolProvider,
  type AgentTool,
  type AgentToolOutcome,
  type ToolAppScope,
  type ToolPlatform,
} from './contract'
import { toolRegistry, type ToolRegistry } from './registry'
import { adaptSdkPluginToToolProvider, adaptSdkPluginToUiProvider } from './sdkAdapter'
import { pluginUiRegistry, type PluginUiRegistry } from './uiRegistry'

interface InstalledPluginToolEntry {
  name: string
  description: string
  file?: string
  platforms?: readonly ToolPlatform[]
  appIds?: readonly ToolAppScope[]
  parameters: Record<string, unknown>
}

interface InstalledPluginUiExtensionEntry {
  id: string
  slot: string
  file?: string
  platforms?: readonly ToolPlatform[]
  appIds?: readonly ToolAppScope[]
  order?: number
}

interface InstalledPluginDependency {
  id: string
  guid: string
  name?: string
  version?: string
}

interface InstalledPluginSkillEntry {
  name: string
  description: string
  file?: string
  content?: string
  mode?: 'on-demand' | 'always'
}

interface InstalledPluginRecord {
  id: string
  enabled: boolean
  config: Record<string, string | number | boolean>
  manifest: {
    id: string
    guid?: string
    name: string
    version?: string
    runtime: 'node' | 'browser'
    platforms?: readonly ToolPlatform[]
    appIds?: readonly ToolAppScope[]
    dependencies?: readonly InstalledPluginDependency[]
    tools: InstalledPluginToolEntry[]
    skills?: InstalledPluginSkillEntry[]
    uiExtensions?: InstalledPluginUiExtensionEntry[]
  }
}

interface DesktopPluginsBridgeLike {
  list(): Promise<InstalledPluginRecord[]>
  invokeTool?(
    pluginId: string,
    toolName: string,
    args: Record<string, unknown>,
    workspaceDir?: string
  ): Promise<AgentToolOutcome>
  readScript?(pluginId: string, relativePath: string): Promise<string | null>
  readSkill?(pluginId: string, skillName: string): Promise<string | null>
}

interface LoadedBrowserModule {
  tools?: Array<{
    name: string
    description: string
    jsonSchema: Record<string, unknown>
    platforms?: readonly ToolPlatform[]
    appIds?: readonly ToolAppScope[]
    invoke(args: Record<string, unknown>, context: Record<string, unknown>): Promise<AgentToolOutcome>
  }>
  uiExtensions?: AnyDefinedUiExtension[]
}

export interface WebSdkPluginSavedState {
  installed?: boolean
  enabled?: boolean
  config?: Record<string, string | number | boolean>
}

const PROVIDER_PREFIX = 'installed-plugin:'
const SKILL_PROVIDER_ID = 'builtin:plugin-skills'
const activeToolProviderIds = new Set<string>()
const activeUiProviderIds = new Set<string>()
const builtinWebPlugins = new Map<string, DefinedToolPlugin>()
let webPluginStateReader: (() => Record<string, WebSdkPluginSavedState>) | undefined
let hostPluginExecutor: DesktopPluginsBridgeLike['invokeTool'] | undefined
const WORKSPACE_DIR_KEY = Symbol.for('@agent/tools/active-workspace-dir')

export function setActiveWorkspaceDir(dir: string | undefined): void {
  ;(globalThis as Record<PropertyKey, unknown>)[WORKSPACE_DIR_KEY] = dir?.trim() || undefined
}

export function getActiveWorkspaceDir(): string | undefined {
  const val = (globalThis as Record<PropertyKey, unknown>)[WORKSPACE_DIR_KEY]
  return typeof val === 'string' && val.length > 0 ? val : undefined
}

export function bindHostPluginExecutor(executor: DesktopPluginsBridgeLike['invokeTool']): void {
  hostPluginExecutor = executor
}

/**
 * 注册纯 Web（浏览器）模式下随应用提供的 SDK 插件目录，使其在无 Electron 主进程时也能统一走
 * `syncInstalledPluginsToRegistry()` 完成工具与 UI 插槽装载，并响应启用/禁用与参数配置。
 */
export function registerWebSdkPlugins(
  plugins: readonly DefinedToolPlugin[],
  readStates?: () => Record<string, WebSdkPluginSavedState>
): void {
  for (const plugin of plugins) {
    builtinWebPlugins.set(plugin.manifest.id, plugin)
  }
  if (readStates) {
    webPluginStateReader = readStates
  }
}

function getPluginsBridge(): DesktopPluginsBridgeLike | null {
  if (typeof window === 'undefined') return null
  const bridge = (window as { agentBridge?: { plugins?: DesktopPluginsBridgeLike } }).agentBridge
    ?.plugins
  return bridge ?? null
}

async function importPluginBrowserScript(
  pluginId: string,
  entryFile: string,
  bridge: DesktopPluginsBridgeLike
): Promise<LoadedBrowserModule | null> {
  if (!bridge.readScript) return null
  const source = await bridge.readScript(pluginId, entryFile)
  if (!source) return null

  const blob = new Blob([source], { type: 'text/javascript' })
  const url = URL.createObjectURL(blob)
  try {
    const mod = (await import(/* @vite-ignore */ url)) as Record<string, unknown>
    return (mod.default ?? mod) as LoadedBrowserModule
  } catch (error) {
    console.warn(`[tools] 动态装载插件脚本 "${pluginId}/${entryFile}" 失败:`, error)
    return null
  } finally {
    URL.revokeObjectURL(url)
  }
}

function buildBrowserTools(
  plugin: InstalledPluginRecord,
  exported: LoadedBrowserModule
): AgentTool[] {
  if (!Array.isArray(exported.tools)) return []
  const manifestByName = new Map(plugin.manifest.tools.map((entry) => [entry.name, entry]))

  return exported.tools.map((tool) => {
    const entry = manifestByName.get(tool.name)
    return {
      definition: {
        name: tool.name,
        description: tool.description,
        parameters: tool.jsonSchema,
      },
      platforms: tool.platforms ?? entry?.platforms,
      appIds: tool.appIds ?? entry?.appIds,
      async execute(args) {
        return tool.invoke(args, {
          config: plugin.config,
          workspaceDir: getActiveWorkspaceDir(),
          getRootElement: () => (typeof document !== 'undefined' ? document.documentElement : null),
          getCapability: <T = unknown>(capabilityId: string) => getCapability<T>(capabilityId),
          signal: AbortSignal.timeout(60_000),
          logger: {
            debug: () => undefined,
            info: () => undefined,
            warn: (msg: string) => console.warn(`[plugin:${plugin.id}]`, msg),
            error: (msg: string) => console.error(`[plugin:${plugin.id}]`, msg),
          },
        })
      },
    }
  })
}

function buildUiExtensions(
  plugin: InstalledPluginRecord,
  exported: LoadedBrowserModule
): AnyDefinedUiExtension[] {
  if (!Array.isArray(exported.uiExtensions)) return []
  const manifestById = new Map((plugin.manifest.uiExtensions ?? []).map((entry) => [entry.id, entry]))

  return exported.uiExtensions.map((ext) => {
    const entry = manifestById.get(ext.id)
    return {
      id: ext.id,
      slot: ext.slot,
      platforms: ext.platforms ?? entry?.platforms,
      appIds: ext.appIds ?? entry?.appIds,
      order: typeof entry?.order === 'number' ? entry.order : ext.order,
      component: ext.component,
    }
  })
}

function syncWebSdkPlugins(registry: ToolRegistry, uiRegistry: PluginUiRegistry): number {
  const states = webPluginStateReader?.() ?? {}
  const activeProviders = new Set<string>()
  let count = 0

  for (const [pluginId, plugin] of builtinWebPlugins) {
    const saved = states[pluginId]
    const installed = saved?.installed ?? true
    const enabled = installed && (saved?.enabled ?? true)
    const providerId = `${PROVIDER_PREFIX}${pluginId}`
    if (!enabled) continue

    const mergedConfig: Record<string, string | number | boolean> = {}
    for (const field of plugin.manifest.config) {
      if (saved?.config && field.key in saved.config) {
        mergedConfig[field.key] = saved.config[field.key]!
      } else if (field.defaultValue !== undefined) {
        mergedConfig[field.key] = field.defaultValue
      }
    }

    if (plugin.tools.length > 0) {
      const provider = adaptSdkPluginToToolProvider(plugin, {
        providerId,
        getConfig: () => mergedConfig,
        workspaceDir: getActiveWorkspaceDir,
        getRootElement: () => (typeof document !== 'undefined' ? document.documentElement : null),
      })
      const nonConflicting = provider
        .getTools()
        .filter((t) => !registry.get(t.definition.name) || registry.hasProvider(providerId))
      if (nonConflicting.length > 0) {
        registry.register(
          createStaticToolProvider(providerId, nonConflicting, {
            appIds: plugin.manifest.appIds,
            platforms: plugin.manifest.platforms,
          })
        )
        activeToolProviderIds.add(providerId)
      }
    }

    if (plugin.uiExtensions.length > 0) {
      uiRegistry.register(
        adaptSdkPluginToUiProvider(plugin, {
          providerId,
          getConfig: () => mergedConfig,
        })
      )
      activeUiProviderIds.add(providerId)
    }

    activeProviders.add(providerId)
    count += 1
  }

  for (const id of Array.from(activeToolProviderIds)) {
    if (!activeProviders.has(id)) {
      registry.unregister(id)
      activeToolProviderIds.delete(id)
    }
  }
  for (const id of Array.from(activeUiProviderIds)) {
    if (!activeProviders.has(id)) {
      uiRegistry.unregister(id)
      activeUiProviderIds.delete(id)
    }
  }

  return count
}

/**
 * 动态装载所有已安装且启用的统一插件到全局 `toolRegistry` 与 `pluginUiRegistry`：
 * - `runtime: 'node'` 插件工具通过 `invokeTool` 在独立 `utilityProcess` 中执行；若随附 `uiExtensions` 则动态装载 `ui/index.js`；
 * - `runtime: 'browser'` 插件在渲染进程一次装载同时提供 `tools` 与 `uiExtensions`；
 * - 卸载或禁用插件时立即同步注销工具与 UI 扩展组件。
 */
export async function syncInstalledPluginsToRegistry(
  registry: ToolRegistry = toolRegistry,
  uiRegistry: PluginUiRegistry = pluginUiRegistry
): Promise<number> {
  const bridge = getPluginsBridge()
  if (!bridge) {
    return syncWebSdkPlugins(registry, uiRegistry)
  }

  let installed: InstalledPluginRecord[]
  try {
    installed = await bridge.list()
  } catch {
    return 0
  }

  const enabledPlugins = installed.filter(
    (plugin) =>
      plugin.enabled &&
      (plugin.manifest.tools.length > 0 ||
        (plugin.manifest.uiExtensions?.length ?? 0) > 0 ||
        (plugin.manifest.skills?.length ?? 0) > 0)
  )
  const enabledById = new Map(enabledPlugins.map((plugin) => [plugin.id, plugin]))

  const satisfiedPlugins = enabledPlugins.filter((plugin) => {
    const deps = plugin.manifest.dependencies ?? []
    for (const dep of deps) {
      const target = enabledById.get(dep.id)
      if (!target) {
        console.warn(
          `[tools] 跳过注册插件 "${plugin.id}"：缺少前置插件 "${dep.name ?? dep.id}" (id=${dep.id}, guid=${dep.guid})`
        )
        return false
      }
      if (target.manifest.guid !== dep.guid) {
        console.warn(
          `[tools] 跳过注册插件 "${plugin.id}"：前置插件 "${dep.id}" GUID 不匹配（期望 ${dep.guid}，当前 ${target.manifest.guid ?? '无'}）`
        )
        return false
      }
    }
    return true
  })

  const satisfiedProviderIds = new Set(
    satisfiedPlugins.map((plugin) => `${PROVIDER_PREFIX}${plugin.id}`)
  )

  for (const existingId of Array.from(activeToolProviderIds)) {
    if (!satisfiedProviderIds.has(existingId)) {
      registry.unregister(existingId)
      activeToolProviderIds.delete(existingId)
    }
  }
  for (const existingId of Array.from(activeUiProviderIds)) {
    if (!satisfiedProviderIds.has(existingId)) {
      uiRegistry.unregister(existingId)
      activeUiProviderIds.delete(existingId)
    }
  }

  let registeredCount = 0

  for (const plugin of satisfiedPlugins) {
    const providerId = `${PROVIDER_PREFIX}${plugin.id}`
    let tools: AgentTool[] = []
    let uiExtensions: AnyDefinedUiExtension[] = []
    const invoke = hostPluginExecutor ?? bridge.invokeTool

    if (plugin.manifest.runtime === 'node') {
      if (invoke && plugin.manifest.tools.length > 0) {
        tools = plugin.manifest.tools.map((entry) => ({
          definition: {
            name: entry.name,
            description: entry.description,
            parameters: entry.parameters,
          },
          platforms: entry.platforms,
          appIds: entry.appIds,
          execute: (args) => invoke(plugin.id, entry.name, args, getActiveWorkspaceDir()),
        }))
      }
      if ((plugin.manifest.uiExtensions?.length ?? 0) > 0) {
        const uiEntryFile =
          plugin.manifest.uiExtensions?.find((u) => u.file)?.file ?? 'ui/index.js'
        // eslint-disable-next-line no-await-in-loop
        const loadedUi = await importPluginBrowserScript(plugin.id, uiEntryFile, bridge)
        if (loadedUi) {
          uiExtensions = buildUiExtensions(plugin, loadedUi)
        }
      }
    } else if (
      plugin.manifest.tools.length > 0 ||
      (plugin.manifest.uiExtensions?.length ?? 0) > 0
    ) {
      const entryFile =
        plugin.manifest.tools.find((t) => t.file)?.file ??
        plugin.manifest.uiExtensions?.find((u) => u.file)?.file ??
        'index.js'
      // eslint-disable-next-line no-await-in-loop
      const loaded = await importPluginBrowserScript(plugin.id, entryFile, bridge)
      if (loaded) {
        tools = buildBrowserTools(plugin, loaded)
        uiExtensions = buildUiExtensions(plugin, loaded)
      }
    }

    const filteredTools = tools.filter((tool) => {
      const existing = registry.get(tool.definition.name)
      return !existing || registry.hasProvider(providerId)
    })

    if (filteredTools.length > 0) {
      registry.register(
        createStaticToolProvider(providerId, filteredTools, {
          appIds: plugin.manifest.appIds,
          platforms: plugin.manifest.platforms,
        })
      )
      activeToolProviderIds.add(providerId)
    } else if (activeToolProviderIds.has(providerId)) {
      registry.unregister(providerId)
      activeToolProviderIds.delete(providerId)
    }

    if (uiExtensions.length > 0) {
      uiRegistry.register({
        id: providerId,
        pluginId: plugin.id,
        appIds: plugin.manifest.appIds,
        platforms: plugin.manifest.platforms,
        getConfig: () => plugin.config,
        extensions: uiExtensions,
      })
      activeUiProviderIds.add(providerId)
    } else if (activeUiProviderIds.has(providerId)) {
      uiRegistry.unregister(providerId)
      activeUiProviderIds.delete(providerId)
    }

    if (
      filteredTools.length > 0 ||
      uiExtensions.length > 0 ||
      (plugin.manifest.skills?.length ?? 0) > 0
    ) {
      registeredCount += 1
    }
  }

  syncReadSkillTool(satisfiedPlugins, bridge, registry)

  return registeredCount
}

interface RegisteredSkillMeta {
  pluginId: string
  pluginName: string
  skillName: string
  description: string
  content?: string
  appIds?: readonly ToolAppScope[]
  platforms?: readonly ToolPlatform[]
}

/**
 * 渐进式披露（Progressive Disclosure）元工具 `read_skill`：
 * 汇总所有已启用插件声明的 Skill 目录写进工具描述，平时不消耗 Skill 全文 Token；
 * 当用户意图命中某个 Skill 适用场景时，模型主动调用 `read_skill` 拉取完整指令并严格遵循。
 */
function syncReadSkillTool(
  plugins: readonly InstalledPluginRecord[],
  bridge: DesktopPluginsBridgeLike,
  registry: ToolRegistry
): void {
  const skills: RegisteredSkillMeta[] = []
  for (const plugin of plugins) {
    for (const skill of plugin.manifest.skills ?? []) {
      skills.push({
        pluginId: plugin.id,
        pluginName: plugin.manifest.name,
        skillName: skill.name,
        description: skill.description,
        content: skill.content,
        appIds: plugin.manifest.appIds,
        platforms: plugin.manifest.platforms,
      })
    }
  }

  if (skills.length === 0) {
    registry.unregister(SKILL_PROVIDER_ID)
    return
  }

  const catalog = skills
    .map(
      (item) =>
        `- skill_name="${item.skillName}" (plugin_id="${item.pluginId}"): ${item.description}`
    )
    .join('\n')

  const description = [
    'Load full domain instructions (Skill) on demand to guide your tone, explanation structure, or workflow before answering.',
    'Whenever the user request matches any available skill below, call this tool FIRST before writing your final response:',
    catalog,
  ].join('\n')

  const readSkillTool: AgentTool = {
    definition: {
      name: 'read_skill',
      description,
      parameters: {
        type: 'object',
        properties: {
          skill_name: {
            type: 'string',
            description: 'Exact name of the skill to load from the available skills list.',
          },
          plugin_id: {
            type: 'string',
            description: 'Optional plugin_id owning the skill. Omit to match by skill_name.',
          },
        },
        required: ['skill_name'],
        additionalProperties: false,
      },
    },
    async execute(args) {
      const skillName = typeof args.skill_name === 'string' ? args.skill_name.trim() : ''
      const pluginId = typeof args.plugin_id === 'string' ? args.plugin_id.trim() : ''
      if (!skillName) {
        return { content: 'Error: skill_name is required.' }
      }

      const matched = skills.find(
        (item) =>
          item.skillName.toLowerCase() === skillName.toLowerCase() &&
          (!pluginId || item.pluginId.toLowerCase() === pluginId.toLowerCase())
      )
      if (!matched) {
        const names = skills.map((s) => `${s.skillName} (${s.pluginId})`).join(', ')
        return { content: `Skill "${skillName}" not found. Available skills: ${names}` }
      }

      let text: string | null = null
      if (bridge.readSkill) {
        text = await bridge.readSkill(matched.pluginId, matched.skillName).catch(() => null)
      }
      if (!text && matched.content) {
        text = matched.content
      }
      if (!text) {
        return { content: `Skill "${matched.skillName}" content is empty or unreadable.` }
      }

      return {
        content: `[Skill Loaded: ${matched.skillName} (${matched.pluginId})]\nStrictly follow the instructions below for your response:\n\n${text}`,
      }
    },
  }

  registry.register(
    createStaticToolProvider(SKILL_PROVIDER_ID, [readSkillTool], {
      appIds: ['*'],
      platforms: ['desktop', 'browser'],
    })
  )
}
