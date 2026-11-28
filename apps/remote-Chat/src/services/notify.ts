import { toaster } from '@agent/design-system'

export function notifyError(title: string, error?: unknown): void {
  toaster.create({
    type: 'error',
    title,
    description: error instanceof Error ? error.message : undefined,
    duration: 9000,
  })
}
