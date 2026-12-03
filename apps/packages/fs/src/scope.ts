import type { FileSystem } from './contract'
import { normalizePath } from './paths'

/**
 * 把一个文件系统裁成它的子树：虚拟路径 `/a.md` 变成 `<prefix>/a.md`。
 *
 * 用前缀而不是多开一个 Workspace，是为了让所有项目共用同一份 OPFS 句柄和目录缓存；
 * 打开十个项目不该意味着十份独立的存储连接。
 */
export function scopeFileSystem(base: FileSystem, prefix: string): FileSystem {
  const root = normalizePath(prefix)
  const at = (path: string) => {
    const normalized = normalizePath(path)
    return normalized === '/' ? root : `${root}${normalized}`
  }

  return {
    readdir: (path) => base.readdir(at(path)),
    readdirEntries: (path) => base.readdirEntries(at(path)),
    isDir: (path) => base.isDir(at(path)),
    exists: (path) => base.exists(at(path)),
    readText: (path) => base.readText(at(path)),
    writeText: (path, content) => base.writeText(at(path), content),
    mkdir: (path) => base.mkdir(at(path)),
    rename: (from, to) => base.rename(at(from), at(to)),
    unlink: (path) => base.unlink(at(path)),
    rmdir: (path) => base.rmdir(at(path)),
  }
}
