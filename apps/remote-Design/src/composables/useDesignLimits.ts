const STORAGE_KEY = 'agent.remote-design.limits.v1'

export interface DesignLimits {
  /** 单轮设计任务允许模型往返推理与调用画布工具的最大轮数 */
  maxRounds: number
  /** 单轮输入上下文 Token 预算上限；0 表示不限制 */
  maxContextTokens: number
}

export const DEFAULT_DESIGN_LIMITS: DesignLimits = {
  maxRounds: 50,
  maxContextTokens: 0,
}

export const DESIGN_LIMITS_BOUNDS = {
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

export function clampDesignLimits(input?: Partial<DesignLimits> | null): DesignLimits {
  const rawBudget = input?.maxContextTokens
  const maxContextTokens =
    typeof rawBudget === 'number' && Number.isFinite(rawBudget) && Math.round(rawBudget) > 0
      ? Math.min(
          Math.max(Math.round(rawBudget), DESIGN_LIMITS_BOUNDS.maxContextTokens.minEnabled),
          DESIGN_LIMITS_BOUNDS.maxContextTokens.max
        )
      : 0

  return {
    maxRounds: clampInt(
      input?.maxRounds,
      DESIGN_LIMITS_BOUNDS.maxRounds.min,
      DESIGN_LIMITS_BOUNDS.maxRounds.max,
      DEFAULT_DESIGN_LIMITS.maxRounds
    ),
    maxContextTokens,
  }
}

export function loadDesignLimits(): DesignLimits {
  if (typeof localStorage === 'undefined') return { ...DEFAULT_DESIGN_LIMITS }
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) return { ...DEFAULT_DESIGN_LIMITS }
    return clampDesignLimits(JSON.parse(raw) as Partial<DesignLimits>)
  } catch {
    return { ...DEFAULT_DESIGN_LIMITS }
  }
}

export function saveDesignLimits(patch: Partial<DesignLimits>): DesignLimits {
  const next = clampDesignLimits({ ...loadDesignLimits(), ...patch })
  if (typeof localStorage !== 'undefined') {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
    } catch {
      // 忽略存储配额异常
    }
  }
  return next
}
