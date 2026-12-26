import { z } from 'zod'

export const pluginRuntimeSchema = z.enum(['node', 'browser'])
export type PluginRuntime = z.infer<typeof pluginRuntimeSchema>

/** 允许运行该插件/工具的宿主平台：desktop（Electron 等桌面壳）或 browser（纯 Web） */
export const pluginPlatformSchema = z.enum(['desktop', 'browser'])
export type PluginPlatform = z.infer<typeof pluginPlatformSchema>

/** 允许注入的目标微前端客户端 ID（'*' 表示所有客户端通用） */
export const pluginAppIdSchema = z.string().trim().min(1)
export type PluginAppId = z.infer<typeof pluginAppIdSchema>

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
  /** 打包后的脚本相对路径，如 tools/index.cjs 或 index.js */
  file: z.string().trim().min(1).optional(),
  /** 可选：单工具级平台约束（缺省继承插件级 platforms） */
  platforms: z.array(pluginPlatformSchema).min(1).optional(),
  /** 可选：单工具级微应用 ID 分流约束（缺省继承插件级 appIds；'*' 表示全客户端） */
  appIds: z.array(pluginAppIdSchema).min(1).optional(),
  /** 标准 JSON Schema (type=object)，直接喂给 LLM */
  parameters: z.record(z.string(), z.unknown()),
})

export type PluginToolEntry = z.infer<typeof pluginToolEntrySchema>

export const pluginUiExtensionSchema = z.object({
  /** 插件内唯一的 UI 扩展 ID */
  id: z.string().trim().min(1),
  /** 挂载目标插槽，例如 `composer:toolbar` */
  slot: z.string().trim().min(1),
  /** 打包后的浏览器 ESM 脚本相对路径，如 index.js 或 ui/index.js */
  file: z.string().trim().min(1).optional(),
  /** 可选：UI 扩展级平台约束（缺省继承插件级 platforms） */
  platforms: z.array(pluginPlatformSchema).min(1).optional(),
  /** 可选：UI 扩展级微应用 ID 分流约束（缺省继承插件级 appIds） */
  appIds: z.array(pluginAppIdSchema).min(1).optional(),
  /** 排序权重（默认 0） */
  order: z.number().int().default(0),
})

export type PluginUiExtensionEntry = z.infer<typeof pluginUiExtensionSchema>

export const pluginSkillModeSchema = z.enum(['on-demand', 'always'])
export type PluginSkillMode = z.infer<typeof pluginSkillModeSchema>

export const pluginDependencySchema = z.object({
  id: z.string().trim().min(1),
  guid: z.string().uuid(),
  name: z.string().trim().min(1).optional(),
  version: z.string().trim().min(1).optional(),
})

export type PluginDependency = z.infer<typeof pluginDependencySchema>

export const pluginSkillEntrySchema = z
  .object({
    name: z.string().trim().min(1),
    description: z.string().trim().min(1),
    file: z.string().trim().min(1).optional(),
    content: z.string().trim().min(1).optional(),
    mode: pluginSkillModeSchema.default('on-demand'),
  })
  .refine((skill) => Boolean(skill.file || skill.content), {
    message: 'Skill 必须提供 file（相对路径）或 content（内联文档）之一',
  })

export type PluginSkillEntry = z.infer<typeof pluginSkillEntrySchema>

/**
 * 统一插件清单契约（manifest.json）：
 * 同时支持 LLM 工具注入（tools）、技能文档（skills）与微应用 UI 插槽扩展（uiExtensions）。
 */
export const pluginManifestSchema = z
  .object({
    id: z.string().trim().min(1),
    guid: z.string().uuid().optional(),
    name: z.string().trim().min(1),
    version: z.string().trim().min(1),
    description: z.string().trim().min(1),
    icon: z.string().optional(),
    author: z.string().optional(),
    runtime: pluginRuntimeSchema.default('node'),
    platforms: z.array(pluginPlatformSchema).min(1).default(['desktop', 'browser']),
    appIds: z.array(pluginAppIdSchema).min(1).default(['*']),
    dependencies: z.array(pluginDependencySchema).default([]),
    config: z.array(pluginConfigFieldSchema).default([]),
    tools: z.array(pluginToolEntrySchema).default([]),
    skills: z.array(pluginSkillEntrySchema).default([]),
    uiExtensions: z.array(pluginUiExtensionSchema).default([]),
  })
  .refine(
    (manifest) =>
      manifest.tools.length > 0 ||
      manifest.skills.length > 0 ||
      manifest.uiExtensions.length > 0,
    {
      message: '插件至少需要声明一个 tool、一个 skill 或一个 uiExtension',
    }
  )

export type PluginManifest = z.infer<typeof pluginManifestSchema>

export function parsePluginManifest(raw: unknown) {
  return pluginManifestSchema.safeParse(raw)
}
