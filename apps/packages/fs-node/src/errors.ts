import { FileSystemError, type FileSystemErrorCode } from '@agent/fs'

/**
 * errno → 端口错误码。业务侧只按 `code` 分支，所以这张表必须在边界上翻译完，
 * 不能让 `EACCES` 之类漏到 UI。
 */
const ERRNO_CODES: Record<string, FileSystemErrorCode> = {
  ENOENT: 'not_found',
  ENOTDIR: 'not_a_directory',
  EISDIR: 'not_a_file',
  EEXIST: 'already_exists',
  ENOTEMPTY: 'not_empty',
  EACCES: 'permission_denied',
  EPERM: 'permission_denied',
  EROFS: 'permission_denied',
  EBUSY: 'permission_denied',
  ENOSPC: 'quota_exceeded',
  EDQUOT: 'quota_exceeded',
  ENAMETOOLONG: 'invalid_path',
  EINVAL: 'invalid_path',
}

export function errnoOf(error: unknown): string | undefined {
  if (typeof error !== 'object' || error === null) return undefined

  const code = (error as { code?: unknown }).code
  return typeof code === 'string' ? code : undefined
}

export function isMissing(error: unknown): boolean {
  const errno = errnoOf(error)
  return errno === 'ENOENT' || errno === 'ENOTDIR'
}

export function toNodeFileSystemError(error: unknown): FileSystemError {
  if (error instanceof FileSystemError) return error

  const errno = errnoOf(error)
  if (errno) {
    return new FileSystemError(ERRNO_CODES[errno] ?? 'unknown', messageOf(error) || errno, { cause: error })
  }

  if (error instanceof Error) {
    return new FileSystemError('unknown', error.message, { cause: error })
  }

  return new FileSystemError('unknown', String(error), { cause: error })
}

function messageOf(error: unknown): string {
  if (error instanceof Error) return error.message
  return String(error)
}
