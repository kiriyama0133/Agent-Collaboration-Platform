import { join, resolve, sep } from 'node:path'
import { FileSystemError, normalizePath } from '@agent/fs'

/**
 * 把虚拟路径落到 root 下。这里是唯一的越界检查点——IPC 的入参来自渲染进程，
 * 一旦放行 `..` 或反斜杠，整台机器的磁盘都可读写。
 */

/** 盘根不能裁：Windows 上 `D:\` 去掉尾分隔符会变成相对盘符 `D:`，join 之后路径就飘了 */
function trimTrailingSep(value: string): string {
  if (value.length <= 1) return value
  if (/^[a-zA-Z]:[\\/]$/.test(value)) return value
  return value.replace(/[\\/]+$/, '')
}

export function rootPath(root: string): string {
  return trimTrailingSep(resolve(root))
}

export function resolveInside(root: string, virtualPath: string): string {
  const normalized = normalizePath(virtualPath)

  // normalizePath 只按 `/` 切分，段里的 `\` 会被 Windows 当成分隔符：`/a\..\b` 会跑出 root。
  // 冒号用于盘符与 NTFS 备用数据流，Windows 文件名本身也不允许，一并拒掉。
  if (normalized.includes('\\') || normalized.includes('\0') || (process.platform === 'win32' && normalized.includes(':'))) {
    throw new FileSystemError('invalid_path', `路径包含非法字符：${virtualPath}`)
  }

  if (normalized === '/') return root

  const target = join(root, normalized)
  const prefix = root.endsWith(sep) ? root : `${root}${sep}`

  if (!target.startsWith(prefix)) {
    throw new FileSystemError('invalid_path', `路径越界：${virtualPath}`)
  }

  return target
}
