import { z, type ZodObject, type ZodRawShape } from 'zod'
import type { ToolContext } from './context'
import { generatePluginGuid } from './guid'
import type { PluginAppId, PluginManifest, PluginPlatform } from './manifest'
import type { DefinedUiExtension, DefineUiExtensionOptions } from './uiContract'

export interface ToolFileChange {
  path: string
  before: string
  after: string
}

export interface ToolImageOutput {
  name: string
  mediaType: string
  dataUrl: string
  size: number
}

export interface ToolExecutionResult {
  content: string
  change?: ToolFileChange
  images?: ToolImageOutput[]
}

export type ToolReturnValue = string | ToolExecutionResult

export interface DefineToolOptions<
  TShape extends ZodRawShape,
  TConfig extends Record<string, unknown> = Record<string, unknown>,
> {
  name: string
  description: string
  platforms?: readonly PluginPlatform[]
  appIds?: readonly PluginAppId[]
  parameters: ZodObject<TShape>
  execute(
    args: z.infer<ZodObject<TShape>>,
    context: ToolContext<TConfig>
  ): Promise<ToolReturnValue> | ToolReturnValue
}

export interface DefinedTool<
  TShape extends ZodRawShape = ZodRawShape,
  TConfig extends Record<string, unknown> = Record<string, unknown>,
> {
  readonly name: string
  readonly description: string
  readonly platforms?: readonly PluginPlatform[]
  readonly appIds?: readonly PluginAppId[]
  readonly parameters: ZodObject<TShape>
  readonly jsonSchema: Record<string, unknown>
  invoke(rawArgs: Record<string, unknown>, context: ToolContext<TConfig>): Promise<ToolExecutionResult>
}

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

export type AnyDefinedUiExtension<
  _TConfig extends Record<string, unknown> = Record<string, unknown>,
> = DefinedUiExtension

export interface DefinedToolPlugin<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  readonly manifest: PluginManifest
  readonly tools: readonly DefinedTool<ZodRawShape, TConfig>[]
  readonly uiExtensions: readonly AnyDefinedUiExtension<TConfig>[]
}

export type DefinedPlugin<TConfig extends Record<string, unknown> = Record<string, unknown>> =
  DefinedToolPlugin<TConfig>

export interface DefinePluginOptions<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  manifest: Omit<
    PluginManifest,
    'guid' | 'tools' | 'skills' | 'uiExtensions' | 'platforms' | 'appIds' | 'dependencies'
  > & {
    guid?: PluginManifest['guid']
    platforms?: PluginManifest['platforms']
    appIds?: PluginManifest['appIds']
    dependencies?: PluginManifest['dependencies']
    tools?: PluginManifest['tools']
    skills?: PluginManifest['skills']
    uiExtensions?: PluginManifest['uiExtensions']
  }
  tools?: readonly DefinedTool<ZodRawShape, TConfig>[]
  uiExtensions?: readonly AnyDefinedUiExtension<TConfig>[]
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
