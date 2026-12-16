import {
  generatePluginGuid,
  pluginDependencySchema,
  pluginPlatformSchema,
  z,
} from '@kiriyama-agent/plugin-tool'

/** 当前宿主微前端 ABI 契约版本（破坏性变更升主版本） */
export const HOST_API_VERSION = '1.0.0'

export const remoteAppNavLabelSchema = z.union([
  z.string().trim().min(1),
  z.record(z.string().trim().min(1), z.string().trim().min(1)),
])
export type RemoteAppNavLabel = z.infer<typeof remoteAppNavLabelSchema>

export const remoteAppNavSectionSchema = z.enum(['primary', 'bottom'])
export type RemoteAppNavSection = z.infer<typeof remoteAppNavSectionSchema>

/**
 * 微应用受控 IPC / Node 能力白名单权限：
 * 严禁向微应用裸露原始 ipcRenderer，所有原生能力必须在此显式声明并经宿主审批/门禁放行。
 */
export const remoteAppPermissionSchema = z.enum([
  /** 调用本微应用归属的进程内 C# Node-API 模块 */
  'native:invoke',
  /** 调用 manifest.dependencies 中声明的 runtime='node' 插件工具（经独立 utilityProcess 隔离执行） */
  'plugin:invoke',
  /** 读写微应用专属私有目录 <userData>/app-data/<appId>/ */
  'storage:private',
  /** 唤起系统原生文件/目录选择框 */
  'dialog:open',
  /** 读写系统剪贴板 */
  'clipboard',
  /** 使用系统默认浏览器打开 http/https 外链 */
  'shell:open-external',
])
export type RemoteAppPermission = z.infer<typeof remoteAppPermissionSchema>

export const remoteAppNativeModuleSchema = z.object({
  /** 微应用包内 C# Node-API 模块相对路径，如 'native/Maf.Chat.dll' */
  entry: z
    .string()
    .trim()
    .min(1)
    .refine((val) => !val.includes('..') && val.endsWith('.dll'), 'nativeModule.entry 必须是包内相对 .dll 路径'),
})
export type RemoteAppNativeModule = z.infer<typeof remoteAppNativeModuleSchema>

export const remoteAppNavSchema = z.object({
  /** 纯文本或语言映射（如 { 'zh-CN': '画布设计', en: 'Design' }），无需改动宿主 locales */
  label: remoteAppNavLabelSchema,
  /** 可选：官方内置应用可复用宿主 @agent/locales 的 i18n key */
  labelKey: z.string().trim().min(1).optional(),
  /** 支持相对文件路径（如 'icon.svg'）、'lucide:<name>' 内置矢量名、或 data: URL */
  icon: z.string().trim().min(1).optional(),
  /** 导航分区：主列表（默认）或底部区 */
  section: remoteAppNavSectionSchema.default('primary'),
  /** 升序排列，越小越靠前 */
  order: z.number().default(100),
})
export type RemoteAppNav = z.infer<typeof remoteAppNavSchema>

export const remoteAppExposesSchema = z.object({
  /** 主内容视图的联邦 expose 路径（如 './App'） */
  app: z.string().trim().min(1).default('./App'),
  /** 可选：注入宿主左侧 SidebarOutlet 的侧边栏组件 expose 路径（如 './Sidebar'） */
  sidebar: z.string().trim().min(1).optional(),
  /** 可选：注入宿主导航栏操作区的组件 expose 路径 */
  navActions: z.string().trim().min(1).optional(),
  /** 可选：注入宿主全局设置面板（SettingsPanel）的设置页签组件 expose 路径（如 './Settings'） */
  settings: z.string().trim().min(1).optional(),
})
export type RemoteAppExposes = z.infer<typeof remoteAppExposesSchema>

export const remoteAppSettingsTabSchema = z.object({
  /** 设置页签唯一 ID（缺省为微应用 id） */
  id: z.string().trim().min(1).optional(),
  /** 设置页签标题（支持纯文本或多语言映射） */
  label: remoteAppNavLabelSchema,
  /** 图标（'lucide:<name>' / 相对路径 / data: URL） */
  icon: z.string().trim().min(1).optional(),
  order: z.number().default(100),
})
export type RemoteAppSettingsTab = z.infer<typeof remoteAppSettingsTabSchema>

/** 宿主顶部 / 底部固定高度 Dock 栏区域（类似 VS Code 顶部工具条与底部状态栏） */
export const dockRegionSchema = z.enum([
  'top-left',
  'top-center',
  'top-right',
  'bottom-left',
  'bottom-right',
])
export type DockRegion = z.infer<typeof dockRegionSchema>

export const dockVisibilityScopeSchema = z.enum(['global', 'active-app'])
export type DockVisibilityScope = z.infer<typeof dockVisibilityScopeSchema>

/** 清单中静态声明的常驻 Dock 组件（宿主启动后无需打开微应用即可懒加载挂载） */
export const remoteAppDockWidgetManifestSchema = z.object({
  id: z.string().trim().min(1),
  region: dockRegionSchema,
  /** 'global' = 全局常驻（默认）；'active-app' = 仅本微应用激活时显示 */
  scope: dockVisibilityScopeSchema.default('global'),
  order: z.number().default(100),
  /** 对应的联邦 expose 路径（如 './StatusWidget'） */
  expose: z.string().trim().min(1),
})
export type RemoteAppDockWidgetManifest = z.infer<typeof remoteAppDockWidgetManifestSchema>

/**
 * 动态微应用清单契约（app.manifest.json）。
 */
export const remoteAppManifestSchema = z.object({
  /** 微应用唯一 ID（同时作为 @agent/tools 的 appId 分流标识，如 'remote-design'） */
  id: z.string().trim().min(1),
  /** Module Federation 联邦模块名（须为合法 JS 标识符，如 'remote_design'） */
  federationName: z
    .string()
    .trim()
    .regex(/^[a-z][a-z0-9_]*$/, 'federationName 必须以小写字母开头，仅含小写字母、数字和下划线'),
  /** RFC 4122 UUID（由 defineRemoteApp / 打包脚本自动基于 id@version 生成） */
  guid: z.string().uuid(),
  name: z.string().trim().min(1),
  version: z.string().trim().min(1),
  description: z.string().trim().min(1),
  author: z.string().trim().min(1).optional(),
  /** 要求的宿主 ABI 兼容范围（如 '^1.0.0'） */
  hostApiVersion: z.string().trim().min(1).default(`^${HOST_API_VERSION}`),
  /** 支持的宿主平台 */
  platforms: z.array(pluginPlatformSchema).min(1).default(['desktop', 'browser']),
  nav: remoteAppNavSchema,
  /** 可选：声明静态注册到宿主全局设置面板（SettingsPanel）的页签元信息（搭配 exposes.settings 使用） */
  settingsTab: remoteAppSettingsTabSchema.optional(),
  /** 可选：静态声明常驻在宿主顶部/底部 Dock 栏的组件（启动即可挂载） */
  dockWidgets: z.array(remoteAppDockWidgetManifestSchema).default([]),
  exposes: remoteAppExposesSchema.default({ app: './App' }),
  /** 联邦入口文件名（默认 'remoteEntry.js'） */
  entry: z.string().trim().min(1).default('remoteEntry.js'),
  /** 可选：微应用自带的 C# Node-API 模块入口（如 { entry: 'native/Maf.Chat.dll' }） */
  nativeModule: remoteAppNativeModuleSchema.optional(),
  /** 可选：应用说明文档相对路径（如 'README.md'），供 remote-Tools 详情页渲染展示 */
  readme: z.string().trim().min(1).optional(),
  /** 依赖的 @kiriyama-agent/plugin-tool 插件列表（id + guid，缺失时 Toast 提醒） */
  dependencies: z.array(pluginDependencySchema).default([]),
  /** 申请的受控 IPC / Node 原生能力白名单（缺省为空数组，零特权） */
  permissions: z.array(remoteAppPermissionSchema).default([]),
  /** 打包脚本写入的制品 SHA-256 校验和 */
  sha256: z.string().trim().min(1).optional(),
})

export type RemoteAppManifest = z.infer<typeof remoteAppManifestSchema>

export type DefineRemoteAppInput = Omit<
  RemoteAppManifest,
  | 'guid'
  | 'hostApiVersion'
  | 'platforms'
  | 'exposes'
  | 'entry'
  | 'dependencies'
  | 'permissions'
  | 'dockWidgets'
  | 'nav'
> & {
  guid?: string
  hostApiVersion?: string
  platforms?: RemoteAppManifest['platforms']
  exposes?: Partial<RemoteAppExposes>
  entry?: string
  dependencies?: RemoteAppManifest['dependencies']
  permissions?: RemoteAppManifest['permissions']
  dockWidgets?: Array<
    Omit<RemoteAppDockWidgetManifest, 'scope' | 'order'> & {
      scope?: DockVisibilityScope
      order?: number
    }
  >
  nav: Omit<RemoteAppNav, 'section' | 'order'> & {
    section?: RemoteAppNavSection
    order?: number
  }
}

export function generateRemoteAppGuid(id: string, version: string): string {
  return generatePluginGuid(`remote-app:${id}`, version)
}

/**
 * 定义微应用清单：自动补齐确定性 GUID、默认 exposes / platforms / hostApiVersion 并通过 Zod 严格校验。
 */
export function defineRemoteApp(input: DefineRemoteAppInput): RemoteAppManifest {
  const candidate = {
    ...input,
    guid: input.guid ?? generateRemoteAppGuid(input.id, input.version),
    hostApiVersion: input.hostApiVersion ?? `^${HOST_API_VERSION}`,
    platforms: input.platforms ?? ['desktop', 'browser'],
    nav: {
      section: 'primary' as const,
      order: 100,
      ...input.nav,
    },
    exposes: {
      app: './App',
      ...input.exposes,
    },
    entry: input.entry ?? 'remoteEntry.js',
    dependencies: input.dependencies ?? [],
    permissions: input.permissions ?? [],
    dockWidgets: (input.dockWidgets ?? []).map((w) => ({
      id: w.id,
      region: w.region,
      scope: w.scope ?? ('global' as const),
      order: w.order ?? 100,
      expose: w.expose,
    })),
  }

  return remoteAppManifestSchema.parse(candidate)
}

export function parseRemoteAppManifest(raw: unknown) {
  return remoteAppManifestSchema.safeParse(raw)
}

/**
 * 解析导航栏展示文本，优先级：
 * 1. labelKey（通过宿主 i18n 翻译命中时）
 * 2. label[currentLocale]（忽略大小写与 -/_ 差异）
 * 3. label['en'] / label 中的首个文本
 * 4. fallbackName
 */
export function resolveRemoteNavLabel(
  nav: Pick<RemoteAppNav, 'label' | 'labelKey'>,
  locale: string,
  fallbackName: string,
  translate?: (key: string) => string
): string {
  if (nav.labelKey && translate) {
    const translated = translate(nav.labelKey)
    if (translated && translated !== nav.labelKey) {
      return translated
    }
  }

  if (typeof nav.label === 'string') {
    return nav.label
  }

  const normalizedLocale = locale.toLowerCase().replaceAll('_', '-')
  for (const [key, value] of Object.entries(nav.label)) {
    if (key.toLowerCase().replaceAll('_', '-') === normalizedLocale) {
      return value
    }
  }

  const langPrefix = normalizedLocale.split('-')[0]
  if (langPrefix) {
    for (const [key, value] of Object.entries(nav.label)) {
      if (key.toLowerCase().split(/[-_]/)[0] === langPrefix) {
        return value
      }
    }
  }

  return nav.label.en ?? Object.values(nav.label)[0] ?? fallbackName
}

function parseSemver(raw: string): [number, number, number] | null {
  const match = raw.trim().match(/^(\d+)\.(\d+)\.(\d+)/)
  if (!match) return null
  return [Number(match[1]), Number(match[2]), Number(match[3])]
}

function compareSemver(a: [number, number, number], b: [number, number, number]): number {
  if (a[0] !== b[0]) return a[0] - b[0]
  if (a[1] !== b[1]) return a[1] - b[1]
  return a[2] - b[2]
}

/**
 * 校验微应用要求的 `hostApiVersion`（支持 `*`、`^x.y.z`、`>=x.y.z`、`x.y.z`）是否与当前宿主兼容。
 */
export function isHostApiCompatible(
  requiredRange: string,
  hostVersion: string = HOST_API_VERSION
): boolean {
  const trimmed = requiredRange.trim()
  if (trimmed === '*' || trimmed === '') return true

  const host = parseSemver(hostVersion)
  if (!host) return false

  if (trimmed.startsWith('^')) {
    const req = parseSemver(trimmed.slice(1))
    if (!req) return false
    return host[0] === req[0] && compareSemver(host, req) >= 0
  }

  if (trimmed.startsWith('>=')) {
    const req = parseSemver(trimmed.slice(2))
    if (!req) return false
    return compareSemver(host, req) >= 0
  }

  const exact = parseSemver(trimmed)
  if (!exact) return false
  return compareSemver(host, exact) === 0
}
