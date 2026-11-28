import { apiConfig, resolveUrl } from '../config'

export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    readonly body?: string
  ) {
    super(message)
    this.name = 'ApiError'
  }
}

export interface RequestOptions extends Omit<RequestInit, 'body'> {
  query?: Record<string, string | number | boolean | null | undefined>
  body?: unknown
  timeoutMs?: number
}

/** 统一的 REST 请求入口：拼接 baseUrl、序列化 JSON、超时中断与非 2xx 归一化 */
export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { query, body, timeoutMs = apiConfig.requestTimeoutMs, headers, ...init } = options

  const url = new URL(resolveUrl(path))
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined) url.searchParams.set(key, String(value))
  }

  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), timeoutMs)

  try {
    const response = await fetch(url, {
      ...init,
      signal: controller.signal,
      headers: { 'Content-Type': 'application/json', ...headers },
      body: body === undefined ? undefined : JSON.stringify(body),
    })

    if (!response.ok) {
      throw new ApiError(response.status, `请求失败：${response.status}`, await response.text())
    }

    return (response.status === 204 ? undefined : await response.json()) as T
  } finally {
    clearTimeout(timer)
  }
}
