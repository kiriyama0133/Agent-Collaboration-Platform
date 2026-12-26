const STORAGE_KEY = 'agent.remote-agent.limits.v1'

export type SummaryModelMode = 'follow_primary' | 'custom'

export interface AgentLimits {
  /** 单轮对话里模型最多往返几轮（一轮＝一次模型请求 + 一轮工具） */
  maxRounds: number
  /** 单轮输入上下文 Token 预算上限；0 表示不限制 */
  maxContextTokens: number
  /** 是否在上下文接近阈值时自动生成持久会话摘要 */
  enableSummarization: boolean
  /** 压缩触发阈值（Tokens）；0 表示按有效预算 75% 自动计算 */
  compressionThresholdTokens: number
  /** 摘要模型模式：跟随主模型或使用独立配置的摘要模型 */
  summaryModelMode: SummaryModelMode
}

export const DEFAULT_AGENT_LIMITS: AgentLimits = {
  maxRounds: 50,
  maxContextTokens: 0,
  enableSummarization: true,
  compressionThresholdTokens: 0,
  summaryModelMode: 'follow_primary',
}

export const AGENT_LIMITS_BOUNDS = {
  maxRounds: { min: 1, max: 100 },
  maxContextTokens: {
    min: 0,
    max: 2_000_000,
    minEnabled: 2_000,
    defaultEnabled: 128_000,
  },
  compressionThresholdTokens: {
    min: 0,
    max: 2_000_000,
    minEnabled: 1_000,
  },
} as const

function clampInt(value: unknown, min: number, max: number, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback
  return Math.min(Math.max(Math.round(value), min), max)
}

export function clampAgentLimits(input?: Partial<AgentLimits> | null): AgentLimits {
  const rawBudget = input?.maxContextTokens
  const maxContextTokens =
    typeof rawBudget === 'number' && Number.isFinite(rawBudget) && Math.round(rawBudget) > 0
      ? Math.min(
          Math.max(Math.round(rawBudget), AGENT_LIMITS_BOUNDS.maxContextTokens.minEnabled),
          AGENT_LIMITS_BOUNDS.maxContextTokens.max
        )
      : 0

  const rawThreshold = input?.compressionThresholdTokens
  let compressionThresholdTokens =
    typeof rawThreshold === 'number' && Number.isFinite(rawThreshold) && Math.round(rawThreshold) > 0
      ? Math.min(
          Math.max(Math.round(rawThreshold), AGENT_LIMITS_BOUNDS.compressionThresholdTokens.minEnabled),
          AGENT_LIMITS_BOUNDS.compressionThresholdTokens.max
        )
      : 0
  if (maxContextTokens > 0 && compressionThresholdTokens > maxContextTokens) {
    compressionThresholdTokens = maxContextTokens
  }

  const summaryModelMode: SummaryModelMode =
    input?.summaryModelMode === 'custom' ? 'custom' : 'follow_primary'

  return {
    maxRounds: clampInt(
      input?.maxRounds,
      AGENT_LIMITS_BOUNDS.maxRounds.min,
      AGENT_LIMITS_BOUNDS.maxRounds.max,
      DEFAULT_AGENT_LIMITS.maxRounds
    ),
    maxContextTokens,
    enableSummarization:
      typeof input?.enableSummarization === 'boolean'
        ? input.enableSummarization
        : DEFAULT_AGENT_LIMITS.enableSummarization,
    compressionThresholdTokens,
    summaryModelMode,
  }
}

export function loadAgentLimits(): AgentLimits {
  if (typeof localStorage === 'undefined') return { ...DEFAULT_AGENT_LIMITS }
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) return { ...DEFAULT_AGENT_LIMITS }
    return clampAgentLimits(JSON.parse(raw) as Partial<AgentLimits>)
  } catch {
    return { ...DEFAULT_AGENT_LIMITS }
  }
}

export function saveAgentLimits(patch: Partial<AgentLimits>): AgentLimits {
  const next = clampAgentLimits({ ...loadAgentLimits(), ...patch })
  if (typeof localStorage !== 'undefined') {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
    } catch {
      // 忽略存储配额异常
    }
  }
  return next
}
