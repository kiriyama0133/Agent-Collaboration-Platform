export type FileSystemErrorCode =
  | 'invalid_path'
  | 'not_found'
  | 'already_exists'
  | 'not_a_directory'
  | 'not_a_file'
  | 'not_empty'
  | 'permission_denied'
  | 'quota_exceeded'
  | 'storage_unavailable'
  | 'no_active_project'
  | 'unknown'

export class FileSystemError extends Error {
  readonly code: FileSystemErrorCode

  constructor(code: FileSystemErrorCode, message: string, options?: { cause?: unknown }) {
    super(message, options)
    this.name = 'FileSystemError'
    this.code = code
  }
}

/** OPFS 的失败全是标准 DOMException 名，这里只做一次翻译，业务侧不用再碰 name 字符串 */
const DOM_ERROR_CODES: Record<string, FileSystemErrorCode> = {
  NotFoundError: 'not_found',
  TypeMismatchError: 'not_a_file',
  InvalidModificationError: 'not_empty',
  NotAllowedError: 'permission_denied',
  SecurityError: 'permission_denied',
  QuotaExceededError: 'quota_exceeded',
  NoModificationAllowedError: 'permission_denied',
}

export function toFileSystemError(error: unknown): FileSystemError {
  if (error instanceof FileSystemError) return error

  if (error instanceof DOMException) {
    return new FileSystemError(
      DOM_ERROR_CODES[error.name] ?? 'unknown',
      error.message || error.name,
      { cause: error }
    )
  }

  if (error instanceof Error) {
    return new FileSystemError('unknown', error.message, { cause: error })
  }

  return new FileSystemError('unknown', String(error), { cause: error })
}
