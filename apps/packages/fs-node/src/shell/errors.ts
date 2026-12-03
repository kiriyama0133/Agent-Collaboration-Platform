import type { ShellFailureCode } from '@agent/platform'

export class ShellError extends Error {
  constructor(
    readonly code: ShellFailureCode,
    message: string
  ) {
    super(message)
    this.name = 'ShellError'
  }
}

export function toShellFailure(error: unknown): { code: ShellFailureCode; message: string } {
  if (error instanceof ShellError) return { code: error.code, message: error.message }
  if (error instanceof Error) return { code: 'unknown', message: error.message }

  return { code: 'unknown', message: String(error) }
}
