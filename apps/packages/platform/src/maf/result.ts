import type { MafErrorDto, MafResult } from '../contracts/maf'

export class MafError extends Error {
  readonly code: string

  constructor(error: MafErrorDto) {
    super(error.message)
    this.name = 'MafError'
    this.code = error.code
  }
}

/** 把 IPC 信封还原成值或异常：调用方只写正常路径，错误码仍保留在 `MafError.code` */
export function unwrapMaf<T>(result: MafResult<T>): T {
  if (result.ok) return result.data
  throw new MafError(result.error)
}

export function isMafError(error: unknown): error is MafError {
  return error instanceof MafError
}
