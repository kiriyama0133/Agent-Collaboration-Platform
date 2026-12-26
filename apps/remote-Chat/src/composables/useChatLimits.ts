const STORAGE_KEY = 'agent.remote-chat.limits.v1'

export interface ChatLimits {
  /** 单轮输入上下文 Token 预算上限；0 表示不限制（交由模型原生上下文窗口决定） */
  maxContextTokens: number
}

export const DEFAULT_CHAT_LIMITS: ChatLimits = {
  maxContextTokens: 0,
}

export const CHAT_LIMITS_BOUNDS = {
  maxContextTokens: {
    min: 0,
    max: 2_000_000,
    minEnabled: 2_000,
    defaultEnabled: 128_000,
  },
} as const

export function clampChatLimits(input?: Partial<ChatLimits> | null): ChatLimits {
  const raw = input?.maxContextTokens
  if (typeof raw !== 'number' || !Number.isFinite(raw)) return { ...DEFAULT_CHAT_LIMITS }
  const rounded = Math.round(raw)
  if (rounded <= 0) return { maxContextTokens: 0 }
  return {
    maxContextTokens: Math.min(
      Math.max(rounded, CHAT_LIMITS_BOUNDS.maxContextTokens.minEnabled),
      CHAT_LIMITS_BOUNDS.maxContextTokens.max
    ),
  }
}

export function loadChatLimits(): ChatLimits {
  if (typeof localStorage === 'undefined') return { ...DEFAULT_CHAT_LIMITS }
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) return { ...DEFAULT_CHAT_LIMITS }
    return clampChatLimits(JSON.parse(raw) as Partial<ChatLimits>)
  } catch {
    return { ...DEFAULT_CHAT_LIMITS }
  }
}

export function saveChatLimits(patch: Partial<ChatLimits>): ChatLimits {
  const next = clampChatLimits({ ...loadChatLimits(), ...patch })
  if (typeof localStorage !== 'undefined') {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
    } catch {
      // 忽略存储配额异常
    }
  }
  return next
}
