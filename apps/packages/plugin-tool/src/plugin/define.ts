import { z, type ZodObject, type ZodRawShape } from 'zod'
import type { PluginManifest } from '../contracts/manifest'
import type { ToolExecutionResult, ToolReturnValue } from '../contracts/tool'
import type { DefinedUiExtension, DefineUiExtensionOptions } from '../contracts/ui'
import type {
  DefinedTool,
  DefinedToolPlugin,
  DefinePluginOptions,
  DefineToolOptions,
} from '../interfaces/plugin'
import { generatePluginGuid } from './guid'

export function normalizeToolResult(result: ToolReturnValue): ToolExecutionResult {
  return typeof result === 'string' ? { content: result } : result
}

export function zodToToolJsonSchema<TShape extends ZodRawShape>(
  schema: ZodObject<TShape>
): Record<string, unknown> {
  const raw = z.toJSONSchema(schema) as Record<string, unknown>
  const cleaned = { ...raw }
  delete cleaned.$schema
  return cleaned
}

export function defineTool<
  TShape extends ZodRawShape,
  TConfig extends Record<string, unknown> = Record<string, unknown>,
>(options: DefineToolOptions<TShape, TConfig>): DefinedTool<TShape, TConfig> {
  const jsonSchema = zodToToolJsonSchema(options.parameters)

  return {
    name: options.name,
    description: options.description,
    platforms: options.platforms ? [...options.platforms] : undefined,
    appIds: options.appIds ? [...options.appIds] : undefined,
    parameters: options.parameters,
    jsonSchema,
    async invoke(rawArgs, context) {
      const parsed = options.parameters.safeParse(rawArgs ?? {})
      if (!parsed.success) {
        const detail = parsed.error.issues
          .map((issue) => `${issue.path.join('.') || 'args'}: ${issue.message}`)
          .join('; ')
        throw new Error(`Invalid arguments for tool "${options.name}": ${detail}`)
      }

      const rawResult = await options.execute(parsed.data, context)
      return normalizeToolResult(rawResult)
    },
  }
}

export function defineUiExtension<
  _TSlotContext = Record<string, unknown>,
  _TConfig extends Record<string, unknown> = Record<string, unknown>,
>(options: DefineUiExtensionOptions): DefinedUiExtension {
  return {
    id: options.id.trim(),
    slot: options.slot.trim(),
    platforms: options.platforms ? [...options.platforms] : undefined,
    appIds: options.appIds ? [...options.appIds] : undefined,
    order: options.order ?? 0,
    component: options.component,
  }
}

export function definePlugin<TConfig extends Record<string, unknown> = Record<string, unknown>>(
  options: DefinePluginOptions<TConfig>
): DefinedToolPlugin<TConfig> {
  const registeredTools = options.tools ?? []
  const registeredUiExtensions = options.uiExtensions ?? []

  const manifestTools: PluginManifest['tools'] =
    options.manifest.tools ??
    registeredTools.map((tool) => {
      const entry: PluginManifest['tools'][number] = {
        name: tool.name,
        description: tool.description,
        parameters: tool.jsonSchema,
      }
      if (tool.platforms) entry.platforms = [...tool.platforms]
      if (tool.appIds) entry.appIds = [...tool.appIds]
      return entry
    })

  const manifestUiExtensions: PluginManifest['uiExtensions'] =
    options.manifest.uiExtensions ??
    registeredUiExtensions.map((ext) => {
      const entry: PluginManifest['uiExtensions'][number] = {
        id: ext.id,
        slot: ext.slot,
        order: ext.order,
      }
      if (ext.platforms) entry.platforms = [...ext.platforms]
      if (ext.appIds) entry.appIds = [...ext.appIds]
      return entry
    })

  return {
    manifest: {
      ...options.manifest,
      guid: options.manifest.guid ?? generatePluginGuid(options.manifest.id, options.manifest.version),
      platforms: options.manifest.platforms ?? ['desktop', 'browser'],
      appIds: options.manifest.appIds ?? ['*'],
      dependencies: options.manifest.dependencies ?? [],
      tools: manifestTools,
      skills: options.manifest.skills ?? [],
      uiExtensions: manifestUiExtensions,
    },
    tools: registeredTools,
    uiExtensions: registeredUiExtensions,
  }
}
