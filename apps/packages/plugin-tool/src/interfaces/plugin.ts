import type { z, ZodObject, ZodRawShape } from 'zod'
import type { PluginAppId, PluginManifest, PluginPlatform } from '../contracts/manifest'
import type { ToolExecutionResult, ToolReturnValue } from '../contracts/tool'
import type { DefinedUiExtension } from '../contracts/ui'
import type { ToolContext } from './context'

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
