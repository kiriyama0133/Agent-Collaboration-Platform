import { DEFAULT_SHELL_LIMITS, clampShellLimits, type ShellLimits } from './shell'

/**
 * 本机偏好。桌面端存在 sqlite（`userData/agent.db`），启动时整份读进内存；
 * web 端没有这份东西——没有设置通道，前端就当默认值用。
 *
 * 分组是按「谁在读」切的：`shell` 是主进程执行命令时的边界，
 * `agent` 是渲染进程每一轮发给后端的参数。新增一类配置＝新增一个分组，
 * 而不是再加一张表。
 */

export interface AgentLimits {
  /** 单轮对话里模型最多往返几轮（一轮＝一次模型请求 + 一轮工具） */
  maxRounds: number
}

export const DEFAULT_AGENT_LIMITS: AgentLimits = { maxRounds: 50 }

/**
 * 可接受范围。后端 `TurnPolicy` 会再夹一次（它是权威），这里只保证
 * 设置面板不会给出一个必然被后端改掉的值。
 */
export const AGENT_LIMITS_BOUNDS = { maxRounds: { min: 1, max: 100 } } as const

/**
 * 模型接入配置。ApiKey 只存在这台机器上（sqlite），后端的内存副本由前端在运行时推过去：
 * 本机文件本来就只有本机读得到，所以"落盘"这件事在这里是安全的。
 */
export interface ProviderConfig {
  endpoint: string
  modelId: string
  apiKey: string
}

export const DEFAULT_PROVIDER_CONFIG: ProviderConfig = { endpoint: '', modelId: '', apiKey: '' }

/** 后端服务器地址配置（留空则回退至环境变量 VITE_API_BASE_URL 或同源反代） */
export interface ServerConfig {
  serverUrl: string
}

export const DEFAULT_SERVER_CONFIG: ServerConfig = { serverUrl: '' }

/** 地址、模型名、key 都不该长到离谱：这是用户手输的，也是最容易被粘错的地方 */
const PROVIDER_FIELD_MAX = 500

export interface AppSettings {
  agent: AgentLimits
  shell: ShellLimits
  provider: ProviderConfig
  server: ServerConfig
}

/** 分组的唯一清单：磁盘上的行、IPC 的 patch、zod 的表都按它对齐 */
export const SETTINGS_GROUPS = ['agent', 'shell', 'provider', 'server'] as const

export type SettingsGroup = (typeof SETTINGS_GROUPS)[number]

export const DEFAULT_APP_SETTINGS: AppSettings = {
  agent: DEFAULT_AGENT_LIMITS,
  shell: DEFAULT_SHELL_LIMITS,
  provider: DEFAULT_PROVIDER_CONFIG,
  server: DEFAULT_SERVER_CONFIG,
} satisfies AppSettings

function clampInt(value: unknown, min: number, max: number, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback

  return Math.min(Math.max(Math.round(value), min), max)
}

export function clampAgentLimits(input?: Partial<AgentLimits> | null): AgentLimits {
  return {
    maxRounds: clampInt(
      input?.maxRounds,
      AGENT_LIMITS_BOUNDS.maxRounds.min,
      AGENT_LIMITS_BOUNDS.maxRounds.max,
      DEFAULT_AGENT_LIMITS.maxRounds
    ),
  }
}

/**
 * 按组合并：patch 里的分组允许只带一部分字段，没带的沿用当前值。
 * 直接 `{ ...current, ...patch }` 会让「只改 maxRounds」把 provider 整组打回默认。
 */
export function mergeAppSettings(current: AppSettings, patch?: Partial<AppSettings> | null): AppSettings {
  return {
    agent: clampAgentLimits({ ...current.agent, ...patch?.agent }),
    shell: clampShellLimits({ ...current.shell, ...patch?.shell }),
    provider: clampProviderConfig({ ...current.provider, ...patch?.provider }),
    server: clampServerConfig({ ...current.server, ...patch?.server }),
  }
}

/** 越界值一律夹到范围内而不是报错：输入来自用户和一份可能被手改过的磁盘文件 */
export function clampAppSettings(input?: Partial<AppSettings> | null): AppSettings {
  return {
    agent: clampAgentLimits(input?.agent),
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
  return {
    endpoint: text(input?.endpoint, DEFAULT_PROVIDER_CONFIG.endpoint),
    modelId: text(input?.modelId, DEFAULT_PROVIDER_CONFIG.modelId),
    // key 不做 trim 之外的加工：它可能有前后不可见字符，改了反而对不上
    apiKey: text(input?.apiKey, DEFAULT_PROVIDER_CONFIG.apiKey),
  }
}

/** preload 注入的设置通道；没有它说明这个平台不保存任何本机配置 */
export interface SettingsBridge {
  /**
   * 读取**已存过**的分组。宿主只负责持久化，不负责知道默认值——
   * 返回 `Partial` 是有意的：缺的组由前端用 `DEFAULT_APP_SETTINGS` 补齐，
   * 这样默认值和 clamp 规则只有一份（`@agent/platform/schema`），不会在宿主侧再写一遍然后漂移。
   */
  get(): Promise<Partial<AppSettings>>
  /** patch 只带要改的分组；返回持久化后的快照（同样是 `Partial`，缺的组由前端补） */
  update(patch: Partial<AppSettings>): Promise<Partial<AppSettings>>
}
