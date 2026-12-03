import {
  createStderrLogger,
  type DefinedToolPlugin,
  type ToolContext,
} from '@kiriyama-agent/tool-sdk'
import { createStaticToolProvider, type AgentTool, type ToolProvider } from './contract'

export interface AdaptSdkPluginOptions<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  /** 覆盖默认 provider id（默认使用 plugin.manifest.id） */
  providerId?: string
  getConfig?: () => TConfig
  getRootElement?: () => Element | null | undefined
  workspaceDir?: () => string | undefined
}

/**
 * 将基于 `@kiriyama-agent/tool-sdk` 编写的标准插件适配为 `@agent/tools` 的 `ToolProvider`，
 * 统一接入 `toolRegistry` 并随会话上报给后端。
 */
export function adaptSdkPluginToToolProvider<
  TConfig extends Record<string, unknown> = Record<string, unknown>,
>(
  plugin: DefinedToolPlugin<TConfig>,
  options: AdaptSdkPluginOptions<TConfig> = {}
): ToolProvider {
  const logger = createStderrLogger(plugin.manifest.id)
  const providerId = options.providerId ?? plugin.manifest.id

  const agentTools: AgentTool[] = plugin.tools.map((tool) => ({
    definition: {
      name: tool.name,
      description: tool.description,
      parameters: tool.jsonSchema,
    },
    async execute(args) {
      const controller = new AbortController()
      const context: ToolContext<TConfig> = {
        logger,
        config: (options.getConfig?.() ?? {}) as Readonly<TConfig>,
        signal: controller.signal,
        workspaceDir: options.workspaceDir?.(),
        getRootElement: options.getRootElement,
      }
      return tool.invoke(args, context)
    },
  }))

  return createStaticToolProvider(providerId, agentTools)
}
