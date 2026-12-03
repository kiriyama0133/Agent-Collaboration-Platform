import type { FileSystem } from './contract'
import { FileSystemError } from './errors'
import { isRootPath, joinPath, normalizePath, parentPath } from './paths'

/**
 * 端口之上的公共语义。这些规则（覆盖写要父目录存在、删根要拒绝、
 * 递归删除先清空）在 OPFS 和 Node 上一模一样，只能写一遍。
 */

async function requireExists(fs: FileSystem, path: string): Promise<void> {
  if (!(await fs.exists(path))) throw new FileSystemError('not_found', `不存在：${path}`)
}

export async function readTextFile(fs: FileSystem, path: string): Promise<string> {
  const target = normalizePath(path)
  await requireExists(fs, target)
  if (await fs.isDir(target)) throw new FileSystemError('not_a_file', `这是个目录：${target}`)
  return fs.readText(target)
}

/** 覆盖写。父目录不存在时直接失败，避免一次笔误悄悄造出一串空目录。 */
export async function writeTextFile(fs: FileSystem, path: string, content: string): Promise<void> {
  const target = normalizePath(path)
  if (isRootPath(target)) throw new FileSystemError('not_a_file', '不能把根目录当文件写')
  if (!(await fs.exists(parentPath(target)))) {
    throw new FileSystemError('not_found', `父目录不存在：${parentPath(target)}`)
  }
  await fs.writeText(target, content)
}

/** 端口只提供单层 mkdir，这里逐级补出来 */
export async function createDirectory(fs: FileSystem, path: string): Promise<void> {
  const target = normalizePath(path)
  if (isRootPath(target)) return
  if (await fs.exists(target)) throw new FileSystemError('already_exists', `已存在：${target}`)
  const parent = parentPath(target)
  if (!(await fs.exists(parent))) await createDirectory(fs, parent)
  await fs.mkdir(target)
}

export async function createFile(fs: FileSystem, path: string, content = ''): Promise<void> {
  const target = normalizePath(path)
  if (await fs.exists(target)) throw new FileSystemError('already_exists', `已存在：${target}`)
  await fs.writeText(target, content)
}

export async function renameEntry(fs: FileSystem, from: string, to: string): Promise<void> {
  const source = normalizePath(from)
  const destination = normalizePath(to)
  if (isRootPath(source)) throw new FileSystemError('permission_denied', '不能重命名根目录')
  await requireExists(fs, source)
  if (await fs.exists(destination)) throw new FileSystemError('already_exists', `已存在：${destination}`)
  await fs.rename(source, destination)
}

/** 递归删除：端口层 rmdir 只吃空目录，所以自己先清空 */
export async function removeEntry(fs: FileSystem, path: string): Promise<void> {
  const target = normalizePath(path)
  if (isRootPath(target)) throw new FileSystemError('permission_denied', '不能删除根目录')
  await requireExists(fs, target)

  if (await fs.isDir(target)) {
    // 一次拿名字+类型，省掉每个子项一次 isDir；删除是显式意图，这里不套忽略规则
    const entries = await fs.readdirEntries(target)
    for (const entry of entries) {
      // eslint-disable-next-line no-await-in-loop -- 删除串行：并行会把整棵子树的 IPC 同时打出去
      await removeEntry(fs, joinPath(target, entry.name))
    }
    await fs.rmdir(target)
    return
  }

  await fs.unlink(target)
}

export async function entryExists(fs: FileSystem, path: string): Promise<boolean> {
  return fs.exists(normalizePath(path))
}
