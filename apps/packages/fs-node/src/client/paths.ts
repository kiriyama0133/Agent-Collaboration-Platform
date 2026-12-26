import { FileSystemError } from './errors'

const INVALID_SEGMENTS = new Set(['..', '.'])

/**
 * 归一成 `/a/b`：补前导斜杠、压掉重复与尾部斜杠。
 * `..` 一律拒绝而不是解析——这里没有符号链接，出现 `..` 只可能是调用方拼错了，
 * 静默解析会把越界访问变成"能跑但写到别处"。
 */
export function normalizePath(input: string): string {
  const trimmed = input.trim()
  if (trimmed.length === 0) return '/'

  const segments: string[] = []
  for (const segment of trimmed.split('/')) {
    if (segment.length === 0) continue
    if (INVALID_SEGMENTS.has(segment)) {
      throw new FileSystemError('invalid_path', `路径不能包含 "${segment}"：${input}`)
    }
    segments.push(segment)
  }

  return segments.length === 0 ? '/' : `/${segments.join('/')}`
}

export function joinPath(base: string, name: string): string {
  const left = normalizePath(base)
  const right = normalizePath(name)
  if (right === '/') return left
  return left === '/' ? right : `${left}${right}`
}

export function parentPath(path: string): string {
  const normalized = normalizePath(path)
  const index = normalized.lastIndexOf('/')
  return index <= 0 ? '/' : normalized.slice(0, index)
}

export function baseName(path: string): string {
  const normalized = normalizePath(path)
  return normalized.slice(normalized.lastIndexOf('/') + 1)
}

export function isRootPath(path: string): boolean {
  return normalizePath(path) === '/'
}
