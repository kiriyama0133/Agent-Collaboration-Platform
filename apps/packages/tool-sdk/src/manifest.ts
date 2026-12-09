import { z } from 'zod'

/**
 * 插件执行侧——描述「工具在哪里执行」，不描述「用什么语言写」。
 *
 * - `native`：由宿主进程原生执行。宿主是哪一种壳由壳自己决定（Avalonia 用 .NET ALC，
 *   历史上的 Electron 用 Node 子进程），插件作者只声明“我要宿主的权限”，不声明实现技术。
 * - `browser`：在 WebView / 浏览器运行时里执行，只能碰 DOM 与页面可见的能力。
 *
 * 之所以不再叫 `node`：这个名字把实现技术焊进了契约，换一次壳就要改一次枚举，
 * 而 `context.ts` 里本来就是按执行侧分叉的（`workspaceDir` 给 native 侧、`getRootElement` 给 browser 侧）。
 */
export const pluginRuntimeSchema = z.enum(['native', 'browser'])
export type PluginRuntime = z.infer<typeof pluginRuntimeSchema>

/** 允许运行该插件/工具的宿主平台：desktop（Electron/Avalonia 等桌面壳）或 browser（纯 Web） */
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
  /** Node 插件必填：单文件 esbuild bundle 后的脚本相对路径，如 tools/scrape.cjs */
  file: z.string().trim().min(1).optional(),  /** 可选：单工具级平台约束（缺省继承插件级 platforms） */
  platforms: z.array(pluginPlatformSchema).min(1).optional(),
  /** 可选：单工具级客户端/微前端 ID 分流约束（缺省继承插件级 appIds；'*' 表示全客户端） */
  appIds: z.array(pluginAppIdSchema).min(1).optional(),
  /** 标准 JSON Schema (type=object)，直接喂给 LLM */
  parameters: z.record(z.string(), z.unknown()),
})

export type PluginToolEntry = z.infer<typeof pluginToolEntrySchema>

export const pluginSkillModeSchema = z.enum(['on-demand', 'always'])
export type PluginSkillMode = z.infer<typeof pluginSkillModeSchema>

/**
 * 前置插件依赖契约：
 * - `id`: 前置插件 ID（如 com.kiriyama.fs）
 * - `guid`: 前置插件打包产物或权威声明的 UUID，防止引用错误插件或错误版本
 */
export const pluginDependencySchema = z.object({
  id: z.string().trim().min(1),
  guid: z.string().uuid(),
  name: z.string().trim().min(1).optional(),
  version: z.string().trim().min(1).optional(),
})

export type PluginDependency = z.infer<typeof pluginDependencySchema>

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
    /** 插件唯一 GUID（RFC 4122 UUID；打包脚本自动生成或由插件显式声明，用于版本与来源防错） */
    guid: z.string().uuid().optional(),
    name: z.string().trim().min(1),
    version: z.string().trim().min(1),
    description: z.string().trim().min(1),
    icon: z.string().optional(),
    author: z.string().optional(),
    /** native: 由宿主进程原生隔离执行；browser: 在渲染进程直接访问 DOM 执行 */
    runtime: pluginRuntimeSchema.default('native'),
    /** 支持的宿主平台：['desktop'] / ['browser'] / ['desktop', 'browser'] */
    platforms: z.array(pluginPlatformSchema).min(1).default(['desktop', 'browser']),
    /** 允许注入的目标微前端客户端 ID 列表（默认 ['*'] 表示全客户端通用） */
    appIds: z.array(pluginAppIdSchema).min(1).default(['*']),
    /** 前置依赖插件列表（启用/安装时校验已安装且 GUID 匹配，缺失时 Toast 提醒用户） */
    dependencies: z.array(pluginDependencySchema).default([]),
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
