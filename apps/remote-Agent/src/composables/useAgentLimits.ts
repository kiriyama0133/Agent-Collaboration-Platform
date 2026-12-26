const STORAGE_KEY = 'agent.remote-agent.limits.v1'

export interface AgentLimits {
  /** 单轮对话里模型最多往返几轮（一轮＝一次模型请求 + 一轮工具） */
  maxRounds: number
  /** 单轮输入上下文 Token 预算上限；0 表示不限制 */
  maxContextTokens: number
}

export const DEFAULT_AGENT_LIMITS: AgentLimits = {
  maxRounds: 50,
  maxContextTokens: 0,
}

export const AGENT_LIMITS_BOUNDS = {
  maxRounds: { min: 1, max: 100 },
  maxContextTokens: {
    min: 0,
    max: 2_000_000,
    minEnabled: 2_000,
    defaultEnabled: 128_000,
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

  return {
    maxRounds: clampInt(
      input?.maxRounds,
      AGENT_LIMITS_BOUNDS.maxRounds.min,
      AGENT_LIMITS_BOUNDS.maxRounds.max,
      DEFAULT_AGENT_LIMITS.maxRounds
    ),
    maxContextTokens,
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
