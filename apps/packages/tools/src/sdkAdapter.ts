import {
  createStderrLogger,
  getCapability,
  type DefinedToolPlugin,
  type ToolContext,
} from '@kiriyama-agent/plugin-tool'
import {
  createStaticToolProvider,
  type AgentTool,
  type ToolAppScope,
  type ToolPlatform,
  type ToolProvider,
} from './contract'
import { toolRegistry, type ToolRegistry } from './registry'
import { pluginUiRegistry, type PluginUiProvider, type PluginUiRegistry } from './uiRegistry'

export interface AdaptSdkPluginOptions<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  /** 覆盖默认 provider id（默认使用 plugin.manifest.id） */
  providerId?: string
  /** 可选覆盖插件级允许注入的微前端 ID 列表（默认取 plugin.manifest.appIds） */
  appIds?: readonly ToolAppScope[]
  /** 可选覆盖插件级允许运行的宿主平台（默认取 plugin.manifest.platforms） */
  platforms?: readonly ToolPlatform[]
  getConfig?: () => TConfig
  getRootElement?: () => Element | null | undefined
  workspaceDir?: () => string | undefined
}

/**
 * 将基于 `@kiriyama-agent/plugin-tool` 编写的标准插件适配为 `@agent/tools` 的 `ToolProvider`，
 * 完整继承插件级与单工具级的 `platforms`（desktop/browser）与 `appIds`（微前端分流）契约。
 */
export function adaptSdkPluginToToolProvider<
  TConfig extends Record<string, unknown> = Record<string, unknown>,
>(
  plugin: DefinedToolPlugin<TConfig>,
  options: AdaptSdkPluginOptions<TConfig> = {}
): ToolProvider {
  const logger = createStderrLogger(plugin.manifest.id)
  const providerId = options.providerId ?? plugin.manifest.id
  const manifestToolByName = new Map(plugin.manifest.tools.map((entry) => [entry.name, entry]))

  const agentTools: AgentTool[] = plugin.tools.map((tool) => {
    const manifestEntry = manifestToolByName.get(tool.name)
    const toolAppIds = tool.appIds ?? manifestEntry?.appIds
    const toolPlatforms = tool.platforms ?? manifestEntry?.platforms
    return {
      definition: {
        name: tool.name,
        description: tool.description,
        parameters: tool.jsonSchema,
      },
      appIds: toolAppIds ? [...toolAppIds] : undefined,
      platforms: toolPlatforms ? [...toolPlatforms] : undefined,
      async execute(args) {
        const controller = new AbortController()
        const context: ToolContext<TConfig> = {
          logger,
          config: (options.getConfig?.() ?? {}) as Readonly<TConfig>,
          signal: controller.signal,
          workspaceDir: options.workspaceDir?.(),
          getRootElement: options.getRootElement,
          getCapability: <T = unknown>(capabilityId: string) => getCapability<T>(capabilityId),
        }
        return tool.invoke(args, context)
      },
    }
  })

  return createStaticToolProvider(providerId, agentTools, {
    appIds: options.appIds ?? plugin.manifest.appIds,
    platforms: options.platforms ?? plugin.manifest.platforms,
  })
}

export function adaptSdkPluginToUiProvider<
  TConfig extends Record<string, unknown> = Record<string, unknown>,
>(
  plugin: DefinedToolPlugin<TConfig>,
  options: AdaptSdkPluginOptions<TConfig> = {}
): PluginUiProvider {
  const providerId = options.providerId ?? plugin.manifest.id
  return {
    id: providerId,
    pluginId: plugin.manifest.id,
    appIds: options.appIds ?? plugin.manifest.appIds,
    platforms: options.platforms ?? plugin.manifest.platforms,
    getConfig: () => ((options.getConfig?.() ?? {}) as Record<string, unknown>),
    extensions: plugin.uiExtensions,
  }
}

/**
 * 一次性将统一插件的 `tools` 与 `uiExtensions` 同时注册到全局 `toolRegistry` 和 `pluginUiRegistry`。
 */
export function registerSdkPlugin<
  TConfig extends Record<string, unknown> = Record<string, unknown>,
>(
  plugin: DefinedToolPlugin<TConfig>,
  options: AdaptSdkPluginOptions<TConfig> & {
    tools?: ToolRegistry
    ui?: PluginUiRegistry
  } = {}
): () => void {
  const targetTools = options.tools ?? toolRegistry
  const targetUi = options.ui ?? pluginUiRegistry
  const cleanups: Array<() => void> = []

  if (plugin.tools.length > 0) {
    cleanups.push(targetTools.register(adaptSdkPluginToToolProvider(plugin, options)))
  }
  if (plugin.uiExtensions.length > 0) {
    cleanups.push(targetUi.register(adaptSdkPluginToUiProvider(plugin, options)))
  }

  return () => {
    for (const cleanup of cleanups) cleanup()
  }
}
