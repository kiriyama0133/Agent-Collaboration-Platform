import { isMafError } from '@kiriyama-agent/remote-sdk'
import { i18n } from '@agent/locales'
import { toaster } from '@agent/design-system'

export function describeServerError(error: unknown): string | undefined {
  if (error === undefined || error === null) return undefined

  if (isMafError(error)) {
    const key = error.code ? `errorCodes.${error.code}` : ''
    if (key && i18n.global.te(key)) return i18n.global.t(key)
    return error.message
  }

  return error instanceof Error ? error.message : String(error)
}

export function notifyError(title: string, error?: unknown): void {
  toaster.create({
    type: 'error',
    title,
    description: describeServerError(error),
    duration: 9000,
  })
}
