import { DEFAULT_SHELL_LIMITS, clampShellLimits, type ShellLimits } from './shell'

/**
 * 本机偏好。桌面端存在 sqlite（`userData/agent.db`），启动时整份读进内存；
 * web 端没有这份东西——没有设置通道，前端就当默认值用。
 *
 * 分组是按「谁在读」切的：`shell` 是主进程执行命令时的边界，
 * `agent` 是渲染进程每一轮发给后端的参数。新增一类配置＝新增一个分组，
 * 而不是再加一张表。
 */

export interface ChatLimits {
  /** 单轮输入上下文 Token 预算上限；0 表示不限制（默认 0，交由模型自身上下文窗口决定） */
  maxContextTokens: number
}

export const DEFAULT_CHAT_LIMITS: ChatLimits = { maxContextTokens: 0 }

export interface AgentLimits {
  /** 单轮对话里模型最多往返几轮（一轮＝一次模型请求 + 一轮工具） */
  maxRounds: number
  /** 单轮输入上下文 Token 预算上限；0 表示不限制（默认 0，交由模型自身上下文窗口决定） */
  maxContextTokens: number
}

export const DEFAULT_AGENT_LIMITS: AgentLimits = { maxRounds: 50, maxContextTokens: 0 }

/**
 * 可接受范围。maxContextTokens 为 0 代表不启用本地上下文裁剪与上限拦截。
 */
export const AGENT_LIMITS_BOUNDS = {
  maxRounds: { min: 1, max: 100 },
  maxContextTokens: {
    min: 0,
    max: 2_000_000,
    minEnabled: 2_000,
    defaultEnabled: 128_000,
  },
} as const

/**
 * 模型接入配置。ApiKey 只存在这台机器上（sqlite），后端的内存副本由前端在运行时推过去：
 * 本机文件本来就只有本机读得到，所以"落盘"这件事在这里是安全的。
 */
export interface ProviderConfig {
  endpoint: string
  modelId: string
  /** 渲染进程读到的永远是空串；仅在用户提交新 Key 时非空传输给主进程 */
  apiKey: string
  /** 主进程是否已保存加密后的 API Key */
  hasApiKey?: boolean
}

export const DEFAULT_PROVIDER_CONFIG: ProviderConfig = {
  endpoint: '',
  modelId: '',
  apiKey: '',
  hasApiKey: false,
}

/** 后端服务器地址配置（留空则回退至环境变量 VITE_API_BASE_URL 或同源反代） */
export interface ServerConfig {
  serverUrl: string
}

export const DEFAULT_SERVER_CONFIG: ServerConfig = { serverUrl: '' }

/** 地址、模型名、key 都不该长到离谱：这是用户手输的，也是最容易被粘错的地方 */
const PROVIDER_FIELD_MAX = 500

export interface AppSettings {
  chat: ChatLimits
  agent: AgentLimits
  design: AgentLimits
  shell: ShellLimits
  provider: ProviderConfig
  server: ServerConfig
}

/** 分组的唯一清单：磁盘上的行、IPC 的 patch、zod 的表都按它对齐 */
export const SETTINGS_GROUPS = ['chat', 'agent', 'design', 'shell', 'provider', 'server'] as const

export type SettingsGroup = (typeof SETTINGS_GROUPS)[number]

export const DEFAULT_APP_SETTINGS: AppSettings = {
  chat: DEFAULT_CHAT_LIMITS,
  agent: DEFAULT_AGENT_LIMITS,
  design: DEFAULT_AGENT_LIMITS,
  shell: DEFAULT_SHELL_LIMITS,
  provider: DEFAULT_PROVIDER_CONFIG,
  server: DEFAULT_SERVER_CONFIG,
} satisfies AppSettings

function clampInt(value: unknown, min: number, max: number, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback

  return Math.min(Math.max(Math.round(value), min), max)
}

function clampContextBudget(value: unknown, fallback = 0): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback
  const rounded = Math.round(value)
  if (rounded <= 0) return 0
  return Math.min(
    Math.max(rounded, AGENT_LIMITS_BOUNDS.maxContextTokens.minEnabled),
    AGENT_LIMITS_BOUNDS.maxContextTokens.max
  )
}

export function clampChatLimits(input?: Partial<ChatLimits> | null): ChatLimits {
  return {
    maxContextTokens: clampContextBudget(
      input?.maxContextTokens,
      DEFAULT_CHAT_LIMITS.maxContextTokens
    ),
  }
}

export function clampAgentLimits(input?: Partial<AgentLimits> | null): AgentLimits {
  return {
    maxRounds: clampInt(
      input?.maxRounds,
      AGENT_LIMITS_BOUNDS.maxRounds.min,
      AGENT_LIMITS_BOUNDS.maxRounds.max,
      DEFAULT_AGENT_LIMITS.maxRounds
    ),
    maxContextTokens: clampContextBudget(
      input?.maxContextTokens,
      DEFAULT_AGENT_LIMITS.maxContextTokens
    ),
  }
}

/**
 * 按组合并：patch 里的分组允许只带一部分字段，没带的沿用当前值。
 * 直接 `{ ...current, ...patch }` 会让「只改 maxRounds」把 provider 整组打回默认。
 */
export function mergeAppSettings(current: AppSettings, patch?: Partial<AppSettings> | null): AppSettings {
  return {
    chat: clampChatLimits({ ...current.chat, ...patch?.chat }),
    agent: clampAgentLimits({ ...current.agent, ...patch?.agent }),
    design: clampAgentLimits({ ...current.design, ...patch?.design }),
    shell: clampShellLimits({ ...current.shell, ...patch?.shell }),
    provider: clampProviderConfig({ ...current.provider, ...patch?.provider }),
    server: clampServerConfig({ ...current.server, ...patch?.server }),
  }
}

/** 越界值一律夹到范围内而不是报错：输入来自用户和一份可能被手改过的磁盘文件 */
export function clampAppSettings(input?: Partial<AppSettings> | null): AppSettings {
  return {
    chat: clampChatLimits(input?.chat),
    agent: clampAgentLimits(input?.agent),
    design: clampAgentLimits(input?.design),
    shell: clampShellLimits(input?.shell),
    provider: clampProviderConfig(input?.provider),
    server: clampServerConfig(input?.server),
  }
}

function text(value: unknown, fallback: string): string {
  return typeof value === 'string' ? value.trim().slice(0, PROVIDER_FIELD_MAX) : fallback
}

export function clampServerConfig(input?: Partial<ServerConfig> | null): ServerConfig {
  const raw = text(input?.serverUrl, DEFAULT_SERVER_CONFIG.serverUrl).replace(/\/+$/, '')
  return { serverUrl: raw }
}

export function clampProviderConfig(input?: Partial<ProviderConfig> | null): ProviderConfig {
  const apiKey = text(input?.apiKey, DEFAULT_PROVIDER_CONFIG.apiKey)
  return {
    endpoint: text(input?.endpoint, DEFAULT_PROVIDER_CONFIG.endpoint),
    modelId: text(input?.modelId, DEFAULT_PROVIDER_CONFIG.modelId),
    apiKey,
    hasApiKey: typeof input?.hasApiKey === 'boolean' ? input.hasApiKey : apiKey.length > 0,
  }
}

/** preload 注入的设置通道；没有它说明这个平台不保存任何本机配置 */
export interface SettingsBridge {
  get(): Promise<AppSettings>
  /** patch 只带要改的分组，返回夹好范围的完整设置——前端不自己算边界 */
  update(patch: Partial<AppSettings>): Promise<AppSettings>
}
