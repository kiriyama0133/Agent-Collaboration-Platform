import {
  createStaticToolProvider,
  type AgentTool,
  type AgentToolOutcome,
  type ToolAppScope,
  type ToolPlatform,
} from './contract'
import { toolRegistry, type ToolRegistry } from './registry'

interface InstalledPluginToolEntry {
  name: string
  description: string
  file?: string
  platforms?: readonly ToolPlatform[]
  appIds?: readonly ToolAppScope[]
  parameters: Record<string, unknown>
}

interface InstalledPluginDependency {
  id: string
  guid: string
  name?: string
  version?: string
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
}

const PROVIDER_PREFIX = 'installed-plugin:'
const activeProviderIds = new Set<string>()
let hostPluginExecutor: DesktopPluginsBridgeLike['invokeTool'] | undefined

/** 由宿主应用在启动认领特权桥后注入一次，避免在 window.agentBridge 上裸露 invokeTool */
export function bindHostPluginExecutor(executor: DesktopPluginsBridgeLike['invokeTool']): void {
  hostPluginExecutor = executor
}

function getPluginsBridge(): DesktopPluginsBridgeLike | null {
  if (typeof window === 'undefined') return null
  const bridge = (window as { agentBridge?: { plugins?: DesktopPluginsBridgeLike } }).agentBridge
    ?.plugins
  return bridge ?? null
}

async function loadBrowserPluginTools(
  plugin: InstalledPluginRecord,
  bridge: DesktopPluginsBridgeLike
): Promise<AgentTool[]> {
  if (!bridge.readScript) return []
  const entryFile = plugin.manifest.tools.find((t) => t.file)?.file ?? 'index.js'
  const source = await bridge.readScript(plugin.id, entryFile)
  if (!source) return []

  const blob = new Blob([source], { type: 'text/javascript' })
  const url = URL.createObjectURL(blob)
  try {
    const mod = (await import(/* @vite-ignore */ url)) as Record<string, unknown>
    const exported = (mod.default ?? mod) as {
      tools?: Array<{
        name: string
        description: string
        jsonSchema: Record<string, unknown>
        platforms?: readonly ToolPlatform[]
        appIds?: readonly ToolAppScope[]
        invoke(args: Record<string, unknown>, context: Record<string, unknown>): Promise<AgentToolOutcome>
      }>
    }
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
  } catch (error) {
    console.warn(`[tools] 动态装载 browser 插件 "${plugin.id}" 失败:`, error)
    return []
  } finally {
    URL.revokeObjectURL(url)
  }
}

/**
 * 动态装载所有已安装且启用的自有插件到全局单例 `toolRegistry`：
 * - `runtime: 'node'` 插件通过 `agentBridge.plugins.invokeTool` 在主进程真正执行 `tools/*.cjs`；
 * - `runtime: 'browser'` 插件在渲染进程动态装载执行；
 * - 严格继承插件级与单工具级的 `platforms`（desktop/browser）与 `appIds`（微前端客户端分流）；
 * - 卸载或禁用插件时立即注销对应 provider，实现热插拔扩展。
 */
export async function syncInstalledPluginsToRegistry(
  registry: ToolRegistry = toolRegistry
): Promise<number> {
  const bridge = getPluginsBridge()
  if (!bridge) return 0

  let installed: InstalledPluginRecord[]
  try {
    installed = await bridge.list()
  } catch {
    return 0
  }

  const nextProviderIds = new Set<string>()
  const enabledPlugins = installed.filter((plugin) => plugin.enabled && plugin.manifest.tools.length > 0)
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

  // 先清理已卸载、已禁用或前置依赖不满足的旧插件 provider
  for (const existingId of activeProviderIds) {
    const stillActive = satisfiedPlugins.some((plugin) => `${PROVIDER_PREFIX}${plugin.id}` === existingId)
    if (!stillActive) {
      registry.unregister(existingId)
      activeProviderIds.delete(existingId)
    }
  }

  let registeredCount = 0

  for (const plugin of satisfiedPlugins) {
    const providerId = `${PROVIDER_PREFIX}${plugin.id}`

    let tools: AgentTool[] = []
    const invoke = hostPluginExecutor ?? bridge.invokeTool
    if (plugin.manifest.runtime === 'node' && invoke) {
      tools = plugin.manifest.tools.map((entry) => ({
        definition: {
          name: entry.name,
          description: entry.description,
          parameters: entry.parameters,
        },
        platforms: entry.platforms,
        appIds: entry.appIds,
        execute: (args) => invoke(plugin.id, entry.name, args),
      }))
    } else if (plugin.manifest.runtime === 'browser') {
      // 顺序装载避免并发 Blob URL 竞争
      // eslint-disable-next-line no-await-in-loop
      tools = await loadBrowserPluginTools(plugin, bridge)
    }

    // 过滤掉与内置 provider 同名的工具（例如内置已加载的 openpencil / snapdom），避免冲突抛错
    const filteredTools = tools.filter((tool) => {
      const existing = registry.get(tool.definition.name)
      return !existing || registry.hasProvider(providerId)
    })

    if (filteredTools.length === 0) continue

    registry.register(
      createStaticToolProvider(providerId, filteredTools, {
        appIds: plugin.manifest.appIds,
        platforms: plugin.manifest.platforms,
      })
    )
    activeProviderIds.add(providerId)
    nextProviderIds.add(providerId)
    registeredCount += 1
  }

  return registeredCount
}
