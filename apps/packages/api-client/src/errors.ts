export interface ServerErrorDescription {
  /** 服务端约定的错误码，前端据此做本地化；无法解析时为 null */
  code: string | null
  message: string
}

/**
 * 服务端错误是一条 JSON 载荷：`{"code":"ai_insufficient_balance","message":"..."}`。
 * SignalR 会在前面拼自己的文案（如 "An error occurred on the server while streaming results."），
 * 所以从第一个 `{` 截到最后一个 `}` 再解析，不要假设整串就是 JSON。
 */
export function parseServerError(error: unknown): ServerErrorDescription {
  const raw =
    error instanceof Error ? error.message : typeof error === 'string' ? error : ''

  const start = raw.indexOf('{')
  const end = raw.lastIndexOf('}')

  if (start >= 0 && end > start) {
    try {
      const parsed = JSON.parse(raw.slice(start, end + 1)) as {
        code?: unknown
        message?: unknown
      }
      if (typeof parsed.message === 'string') {
        return { code: typeof parsed.code === 'string' ? parsed.code : null, message: parsed.message }
      }
    } catch {
      // 不是服务端载荷，退回原文
    }
  }

  return { code: null, message: raw.trim() }
}
