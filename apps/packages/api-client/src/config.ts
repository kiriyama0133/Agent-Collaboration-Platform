const env = import.meta.env

function readPositiveInt(value: string | undefined, fallback: number): number {
  const parsed = Number(value)
  return Number.isFinite(parsed) && parsed > 0 ? parsed : fallback
}

/** baseUrl 留空即同源（部署在 Nginx 反代之后） */
export const apiConfig = {
  baseUrl: (env.VITE_API_BASE_URL ?? '').replace(/\/+$/, ''),
  conversationHubPath: env.VITE_API_CONVERSATION_HUB_PATH ?? '/hubs/conversations',
  aiHubPath: env.VITE_API_AI_HUB_PATH ?? '/hubs/ai',
  requestTimeoutMs: readPositiveInt(env.VITE_API_TIMEOUT_MS, 15_000),
  hubConnectTimeoutMs: readPositiveInt(env.VITE_HUB_CONNECT_TIMEOUT_MS, 10_000),
}

export function resolveUrl(path: string): string {
  return `${apiConfig.baseUrl}${path.startsWith('/') ? path : `/${path}`}`
}
