import { HubConnectionTimeoutError, parseServerError } from '@agent/api-client'
import { i18n } from '@agent/locales'
import { toaster } from '@agent/design-system'

const NETWORK_ERROR_PATTERN =
  /failed to complete negotiation|failed to fetch|networkerror|err_connection|econnrefused|load failed|connection closed|unable to connect|websocket/i

/** 服务端错误码与传输层网络异常 → 用户友好的本地化文案 */
export function describeServerError(error: unknown): string | undefined {
  if (error === undefined || error === null) return undefined

  if (error instanceof HubConnectionTimeoutError) {
    return i18n.global.t('chat.connectionTimeoutHint')
  }

  const { code, message } = parseServerError(error)
  const key = code ? `errorCodes.${code}` : ''
  if (key && i18n.global.te(key)) return i18n.global.t(key)

  if (message && NETWORK_ERROR_PATTERN.test(message)) {
    return i18n.global.t('chat.serverUnreachableHint')
  }

  return message || undefined
}

export function notifyError(title: string, error?: unknown): void {
  toaster.create({
    type: 'error',
    title,
    description: describeServerError(error),
    duration: 9000,
  })
}
