import { parseServerError } from '@agent/api-client'
import { i18n } from '@agent/locales'
import { toaster } from '@agent/design-system'

/** 服务端错误码 → 本地化文案；未收录的码回落到服务端给的兜底文案 */
export function describeServerError(error: unknown): string | undefined {
  if (error === undefined || error === null) return undefined

  const { code, message } = parseServerError(error)
  const key = code ? `errorCodes.${code}` : ''
  if (key && i18n.global.te(key)) return i18n.global.t(key)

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
