/**
 * 平台内置微前端应用 ID 常量。
 * 未来新增微前端（如 workflow / knowledge / 自定义扩展）可直接使用任意字符串 ID。
 *
 * 工具或 Provider 通过 `appIds` 声明允许注入的目标微前端集合：
 * - `undefined` / 空数组 / 包含 `'*'`：全局工具（所有微前端可用，如用户安装的通用第三方插件）
 * - 指定应用列表（如 `[MICRO_APP_IDS.agent]`）：仅注入到指定微前端，避免跨应用泄漏
 */
export const MICRO_APP_IDS = {
  chat: 'remote-chat',
  agent: 'remote-agent',
  design: 'remote-design',
  tools: 'remote-tools',
  workflow: 'remote-workflow',
  knowledge: 'remote-knowledge',
} as const

export type BuiltinMicroAppId = (typeof MICRO_APP_IDS)[keyof typeof MICRO_APP_IDS]
export type ToolAppId = BuiltinMicroAppId | (string & {})
export const ALL_MICRO_APPS = '*' as const
export type ToolAppScope = ToolAppId | typeof ALL_MICRO_APPS
export type ToolPlatform = 'desktop' | 'browser'

export interface ToolVisibilityFilter {
  /** 目标微前端客户端 ID（如 remote-design / remote-agent） */
  appId?: ToolAppId
  /** 目标宿主运行平台；缺省由注册表按当前运行环境自动判定 */
  platform?: ToolPlatform
}

export interface StaticToolProviderOptions {
  appIds?: readonly ToolAppScope[]
  platforms?: readonly ToolPlatform[]
}

/**
 * 前端工具的统一契约。这三个字段会被原样送到后端、再进模型 prompt：
 * 名字进 function.name，描述进 function.description，parameters 进 parameters。
 *
 * 注意这里**不描述执行**：工具实现在各自拥有能力的一端（OPFS / Electron 主进程 / DOM / MCP），
 * 后端只拿到声明，调用时再把参数送回来。
 */
export interface AgentToolDefinition {
  name: string
  description: string
  /** JSON Schema；必须是 type=object，后端会校验形状否则整条丢弃 */
  parameters: Record<string, unknown>
}

/** 一次落盘的前后快照。只给 UI 渲染 diff，永远不进模型上下文（否则一轮改动要花两份 token） */
export interface AgentFileChange {
  path: string
  before: string
  after: string
}

/**
 * 工具产出的图片（截图等）。工具结果本身只能是文本，图片要单独回填：
 * 后端会把它补成一条带 image content 的消息，模型才真的看得见。
 */
export interface AgentImage {
  name: string
  /** image/png | image/jpeg | image/webp */
  mediaType: string
  /** data:image/jpeg;base64,... */
  dataUrl: string
  size: number
}

export interface AgentToolOutcome {
  /** 回填给模型的纯文本 */
  content: string
  /** 有实际内容变化时才带；写同样的内容不算变更 */
  change?: AgentFileChange
  /** 截图之类的图片产出；只给模型看，不落盘 */
  images?: AgentImage[]
}

export interface AgentTool {
  definition: AgentToolDefinition
  /** 可选：单工具级微前端注入范围，覆盖所在 Provider 的 appIds */
  readonly appIds?: readonly ToolAppScope[]
  /** 可选：单工具级宿主平台约束（desktop / browser），覆盖所在 Provider 的 platforms */
  readonly platforms?: readonly ToolPlatform[]
  /** 抛错由调用方翻成 failed=true 的结果，不必自己吞 */
  execute(args: Record<string, unknown>): Promise<string | AgentToolOutcome>
}

/**
 * 工具提供者契约：每个能力域（文件系统、Shell、截图、OpenPencil、MCP Server）各自实现一个 provider，
 * 注册到 ToolRegistry 后按目标微前端 ID + 宿主平台严格分流，彼此不直接耦合也不跨应用/跨平台泄漏。
 */
export interface ToolProvider {
  /** 唯一标识；同 id 重复注册会替换旧 provider（例如设置变更后重建工具边界） */
  readonly id: string
  /** 可选：该 Provider 允许注入的微前端 ID 列表；缺省或包含 '*' 表示全局可用 */
  readonly appIds?: readonly ToolAppScope[]
  /** 可选：该 Provider 允许运行的宿主平台（desktop / browser）；缺省表示双端可用 */
  readonly platforms?: readonly ToolPlatform[]
  getTools(): readonly AgentTool[]
  /** 可选：provider 内部工具清单变化时主动通知注册表，返回取消订阅函数 */
  subscribe?(onChange: () => void): () => void
}

export function detectCurrentToolPlatform(): ToolPlatform {
  return typeof window !== 'undefined' && 'agentBridge' in window ? 'desktop' : 'browser'
}

export function isToolVisibleForApp(
  tool: AgentTool,
  provider: ToolProvider,
  appId?: ToolAppId
): boolean {
  if (!appId) return true
  const scope = tool.appIds ?? provider.appIds
  if (!scope || scope.length === 0) return true
  return scope.includes(ALL_MICRO_APPS) || scope.includes(appId)
}

export function isToolAllowedOnPlatform(
  tool: AgentTool,
  provider: ToolProvider,
  platform?: ToolPlatform
): boolean {
  if (!platform) return true
  const allowed = tool.platforms ?? provider.platforms
  if (!allowed || allowed.length === 0) return true
  return allowed.includes(platform)
}

export function isToolAllowed(
  tool: AgentTool,
  provider: ToolProvider,
  filter?: ToolVisibilityFilter
): boolean {
  const effectivePlatform = filter?.platform ?? detectCurrentToolPlatform()
  return (
    isToolAllowedOnPlatform(tool, provider, effectivePlatform) &&
    isToolVisibleForApp(tool, provider, filter?.appId)
  )
}

export function toOutcome(result: string | AgentToolOutcome): AgentToolOutcome {
  return typeof result === 'string' ? { content: result } : result
}

export function createStaticToolProvider(
  id: string,
  tools: readonly AgentTool[],
  scopeOrOptions?: readonly ToolAppScope[] | StaticToolProviderOptions
): ToolProvider {
  const snapshot = [...tools]
  const options: StaticToolProviderOptions = Array.isArray(scopeOrOptions)
    ? { appIds: scopeOrOptions }
    : ((scopeOrOptions as StaticToolProviderOptions | undefined) ?? {})

  return {
    id,
    appIds: options.appIds ? [...options.appIds] : undefined,
    platforms: options.platforms ? [...options.platforms] : undefined,
    getTools: () => snapshot,
  }
}
