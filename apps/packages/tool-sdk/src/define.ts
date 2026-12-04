import { z, type ZodObject, type ZodRawShape } from 'zod'
import type { ToolContext } from './context'
import type { PluginManifest } from './manifest'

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
  parameters: ZodObject<TShape>
  execute(args: z.infer<ZodObject<TShape>>, context: ToolContext<TConfig>): Promise<ToolReturnValue> | ToolReturnValue
}

export interface DefinedTool<
  TShape extends ZodRawShape = ZodRawShape,
  TConfig extends Record<string, unknown> = Record<string, unknown>,
> {
  readonly name: string
  readonly description: string
  readonly parameters: ZodObject<TShape>
  /** 由 Zod Schema 自动生成的标准 JSON Schema (type=object)，可直接喂给 LLM */
  readonly jsonSchema: Record<string, unknown>
  /** 先做 Zod 运行时参数校验，通过后再执行底层函数 */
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
  // 去掉 $schema 元字段，保持传给 OpenAI / 各类 LLM 端点的 JSON Schema 干净兼容
  delete cleaned.$schema
  return cleaned
}

/**
 * 定义单个工具：一次 Zod Schema 同时提供 TypeScript 静态推导、运行时入参校验与 LLM JSON Schema 生成。
 */
export function defineTool<
  TShape extends ZodRawShape,
  TConfig extends Record<string, unknown> = Record<string, unknown>,
>(options: DefineToolOptions<TShape, TConfig>): DefinedTool<TShape, TConfig> {
  const jsonSchema = zodToToolJsonSchema(options.parameters)

  return {
    name: options.name,
    description: options.description,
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

export interface DefinedToolPlugin<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  readonly manifest: PluginManifest
  readonly tools: readonly DefinedTool<ZodRawShape, TConfig>[]
}

export interface DefinePluginOptions<TConfig extends Record<string, unknown> = Record<string, unknown>> {
  manifest: Omit<PluginManifest, 'tools' | 'skills'> & {
    tools?: PluginManifest['tools']
    skills?: PluginManifest['skills']
  }
  tools?: readonly DefinedTool<ZodRawShape, TConfig>[]
}

/**
 * 将元数据契约与一组工具实现组装为完整插件：
 * 若 manifest 未手写 tools 数组，自动从 defineTool 推导 name / description / parameters JSON Schema。
 */
export function definePlugin<TConfig extends Record<string, unknown> = Record<string, unknown>>(
  options: DefinePluginOptions<TConfig>
): DefinedToolPlugin<TConfig> {
  const registeredTools = options.tools ?? []
  const manifestTools: PluginManifest['tools'] =
    options.manifest.tools ??
    registeredTools.map((tool) => ({
      name: tool.name,
      description: tool.description,
      parameters: tool.jsonSchema,
    }))

  return {
    manifest: {
      ...options.manifest,
      tools: manifestTools,
      skills: options.manifest.skills ?? [],
    },
    tools: registeredTools,
  }
}
