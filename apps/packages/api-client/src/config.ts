const env = import.meta.env

const SERVER_URL_OVERRIDE_KEY = Symbol.for('@agent/api-client/server-url')

function readPositiveInt(value: string | undefined, fallback: number): number {
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : fallback
}

function getOverrideBaseUrl(): string {
  const raw = (globalThis as Record<PropertyKey, unknown>)[SERVER_URL_OVERRIDE_KEY]
  return typeof raw === 'string' ? raw.trim().replace(/\/+$/, '') : ''
}

const envBaseUrl = (env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '')

/**
 * 运行时动态更新后端服务地址（通过 Symbol.for 跨所有动态微应用实时共享）。
 * 传空字符串表示回退至环境变量 `VITE_API_BASE_URL` 或同源反代。
 */
export function setApiBaseUrl(url: string): void {
  const normalized = url.trim().replace(/\/+$/, '')
  ;(globalThis as Record<PropertyKey, unknown>)[SERVER_URL_OVERRIDE_KEY] = normalized
}

export function getApiBaseUrl(): string {
  return getOverrideBaseUrl() || envBaseUrl
}

/** baseUrl 优先读取设置面板中保存的 serverUrl，留空则回退至 env / 同源反代 */
export const apiConfig = {
  get baseUrl(): string {
    return getApiBaseUrl()
  },
  conversationHubPath: env.VITE_API_CONVERSATION_HUB_PATH ?? '/hubs/conversations',
  aiHubPath: env.VITE_API_AI_HUB_PATH ?? '/hubs/ai',
  requestTimeoutMs: readPositiveInt(env.VITE_API_TIMEOUT_MS, 15_000),
  hubConnectTimeoutMs: readPositiveInt(env.VITE_HUB_CONNECT_TIMEOUT_MS, 10_000),
}

export function resolveUrl(path: string): string {
  return `${apiConfig.baseUrl}${path.startsWith('/') ? path : `/${path}`}`
}
