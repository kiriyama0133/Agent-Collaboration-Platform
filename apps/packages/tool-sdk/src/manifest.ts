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

export const pluginSkillModeSchema = z.enum(['on-demand', 'always'])
export type PluginSkillMode = z.infer<typeof pluginSkillModeSchema>

/**
 * 插件随附的 Skill 文档契约（渐进式披露）：
 * - on-demand（默认）：每轮仅注入 name + description 摘要，模型命中时再按需读取 SKILL.md 正文
 * - always：短规则直接随工具声明注入 System Prompt（受宿主长度保护）
 */
export const pluginSkillEntrySchema = z
  .object({
    /** 技能唯一标识（建议 kebab-case，如 web-scraping-playbook） */
    name: z.string().trim().min(1),
    /** 触发条件与简要说明（注入 System Prompt 摘要供模型判断是否读取） */
    description: z.string().trim().min(1),
    /** 插件包内的 Markdown 文档相对路径，如 skills/visual-debugging/SKILL.md */
    file: z.string().trim().min(1).optional(),
    /** 浏览器内联插件可直接提供 Markdown 正文，与 file 二选一 */
    content: z.string().trim().min(1).optional(),
    mode: pluginSkillModeSchema.default('on-demand'),
  })
  .refine((skill) => Boolean(skill.file || skill.content), {
    message: 'Skill 必须提供 file（相对路径）或 content（内联文档）之一',
  })

export type PluginSkillEntry = z.infer<typeof pluginSkillEntrySchema>

/**
 * 自有工具 / 技能插件的元数据与配置契约（manifest.json）。
 * 支持：纯 Tool 插件、Tool + Skill 组合插件、纯 Skill 文档包。
 */
export const pluginManifestSchema = z
  .object({
    id: z.string().trim().min(1),
    name: z.string().trim().min(1),
    version: z.string().trim().min(1),
    description: z.string().trim().min(1),
    icon: z.string().optional(),
    author: z.string().optional(),
    /** node: 打包为 tools/*.cjs 在宿主 Node/主进程隔离执行；browser: 在渲染进程直接访问 DOM 执行 */
    runtime: pluginRuntimeSchema.default('node'),
    config: z.array(pluginConfigFieldSchema).default([]),
    tools: z.array(pluginToolEntrySchema).default([]),
    skills: z.array(pluginSkillEntrySchema).default([]),
  })
  .refine((manifest) => manifest.tools.length > 0 || manifest.skills.length > 0, {
    message: '插件至少需要声明一个 tool 或一个 skill',
  })

export type PluginManifest = z.infer<typeof pluginManifestSchema>

export function parsePluginManifest(raw: unknown) {
  return pluginManifestSchema.safeParse(raw)
}
