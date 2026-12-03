import { mkdir, readFile, readdir, rename, rmdir, stat, unlink, writeFile } from 'node:fs/promises'
import type { FileEntry, FileSystem } from '@agent/fs'
import { isMissing, toNodeFileSystemError } from './errors'
import { resolveInside } from './paths'

async function guard<T>(task: () => Promise<T>): Promise<T> {
  try {
    return await task()
  } catch (error) {
    throw toNodeFileSystemError(error)
  }
}

/**
 * Node 后端。虚拟路径 `/a/b` 映射到 `<root>/a/b`，其余语义与 OPFS 实现逐条对齐：
 * 单层 mkdir、rmdir 只删空目录、writeText 不建父目录——上层 `operations.ts` 依赖这些约定。
 */
export function createNodeFileSystem(root: string): FileSystem {
  const at = (path: string) => resolveInside(root, path)

  return {
    readdir: (path) => guard(() => readdir(at(path))),
    // withFileTypes：一次 syscall 拿到名字和类型，树和 list_dir 不用再逐个 stat
    readdirEntries: (path) =>
      guard(async () =>
        (await readdir(at(path), { withFileTypes: true })).map(
          (entry): FileEntry => ({ name: entry.name, type: entry.isDirectory() ? 'directory' : 'file' })
        )
      ),
    isDir: (path) =>
      guard(async () => {
        try {
          return (await stat(at(path))).isDirectory()
        } catch (error) {
          if (isMissing(error)) return false
          throw error
        }
      }),
    exists: (path) =>
      guard(async () => {
        try {
          await stat(at(path))
          return true
        } catch (error) {
          if (isMissing(error)) return false
          throw error
        }
      }),
    readText: (path) => guard(() => readFile(at(path), 'utf8')),
    writeText: (path, content) => guard(() => writeFile(at(path), content, 'utf8')),
    // 不带 recursive：契约要求父目录已存在，递归建目录由上层 createDirectory 逐级补
    mkdir: (path) => guard(() => mkdir(at(path))),
    rename: (from, to) => guard(() => rename(at(from), at(to))),
    unlink: (path) => guard(() => unlink(at(path))),
    rmdir: (path) => guard(() => rmdir(at(path))),
  }
}
