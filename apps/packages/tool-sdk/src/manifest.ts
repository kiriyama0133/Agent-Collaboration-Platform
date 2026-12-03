import { z } from 'zod'

export const pluginRuntimeSchema = z.enum(['node', 'browser'])
export type PluginRuntime = z.infer<typeof pluginRuntimeSchema>

export const pluginConfigFieldTypeSchema = z.enum(['string', 'number', 'boolean', 'secret'])
export type PluginConfigFieldType = z.infer<typeof pluginConfigFieldTypeSchema>

export const pluginConfigFieldSchema = z.object({
  key: z.string().trim().min(1),
  label: z.string().trim().min(1),
  type: pluginConfigFieldTypeSchema.default('string'),
  required: z.boolean().default(false),
  description: z.string().optional(),
  placeholder: z.string().optional(),
  defaultValue: z.union([z.string(), z.number(), z.boolean()]).optional(),
})

export type PluginConfigField = z.infer<typeof pluginConfigFieldSchema>

export const pluginToolEntrySchema = z.object({
  /** 对应 *.cjs 文件中的导出名称（或 browser 插件中的工具名） */
  name: z.string().trim().min(1),
  description: z.string().trim().min(1),
  /** Node 插件必填：单文件 esbuild bundle 后的脚本相对路径，如 tools/scrape.cjs */
  file: z.string().trim().min(1).optional(),
  /** 标准 JSON Schema (type=object)，直接喂给 LLM */
  parameters: z.record(z.string(), z.unknown()),
})

export type PluginToolEntry = z.infer<typeof pluginToolEntrySchema>

/**
 * 自有工具插件的元数据与配置契约（manifest.json）
 */
export const pluginManifestSchema = z.object({
  id: z.string().trim().min(1),
  name: z.string().trim().min(1),
  version: z.string().trim().min(1),
  description: z.string().trim().min(1),
  icon: z.string().optional(),
  author: z.string().optional(),
  /** node: 打包为 tools/*.cjs 在宿主 Node/主进程隔离执行；browser: 在渲染进程直接访问 DOM 执行 */
  runtime: pluginRuntimeSchema.default('node'),
  config: z.array(pluginConfigFieldSchema).default([]),
  tools: z.array(pluginToolEntrySchema).min(1),
})

export type PluginManifest = z.infer<typeof pluginManifestSchema>

export function parsePluginManifest(raw: unknown) {
  return pluginManifestSchema.safeParse(raw)
}
