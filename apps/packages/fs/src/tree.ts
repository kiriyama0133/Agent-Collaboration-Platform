import type { FileSystem } from './contract'
import { isIgnoredName } from './ignore'
import { joinPath, normalizePath } from './paths'

export interface FileNode {
  path: string
  name: string
  type: 'file' | 'directory'
  children?: FileNode[]
  /** 懒加载标记：false/undefined 表示该目录尚未读取子项，展开时再按需拉取 */
  loaded?: boolean
}

export interface TreeLimits {
  /** 目录层级上限。再深的位置界面也翻不动，模型也能用 list_dir 逐层进去 */
  maxDepth: number
  /** 节点总数上限。选到巨型目录时宁可只显示一部分，也不能把页面拖死 */
  maxNodes: number
}

export const DEFAULT_TREE_LIMITS: TreeLimits = { maxDepth: 12, maxNodes: 5_000 }

function sortNodes(nodes: FileNode[]): FileNode[] {
  return nodes.toSorted((left, right) => {
    if (left.type !== right.type) return left.type === 'directory' ? -1 : 1
    return left.name.localeCompare(right.name, 'zh-Hans-CN', { numeric: true })
  })
}

/**
 * 按需只读取单个目录的直接子项（1 次 IPC 往返，不递归深扫）。
 * 目录节点初始 `loaded: false`，在文件浏览器展开该目录时再按需加载。
 */
export async function readDirectoryChildren(fs: FileSystem, dirPath = '/'): Promise<FileNode[]> {
  const normalized = normalizePath(dirPath)
  const entries = (await fs.readdirEntries(normalized)).filter((entry) => !isIgnoredName(entry.name))
  const nodes: FileNode[] = entries.map((entry) => {
    const childPath = joinPath(normalized, entry.name)
    return entry.type === 'directory'
      ? { path: childPath, name: entry.name, type: 'directory', loaded: false }
      : { path: childPath, name: entry.name, type: 'file' }
  })
  return sortNodes(nodes)
}

/**
 * 递归读出一棵目录树。
 *
 * 逐目录串行：一次 `readdirEntries` 拿到名字和类型，进下一层前不动兄弟目录。
 * 并行递归看着更快，但每个 Promise.all 都会把整棵子树同时在飞——正是那种
 * 「几十万个并发 IPC / VNode 一起建」的写法把内存打满的。
 */
export async function readTree(fs: FileSystem, root = '/', limits: Partial<TreeLimits> = {}): Promise<FileNode[]> {
  const maxDepth = limits.maxDepth ?? DEFAULT_TREE_LIMITS.maxDepth
  const budget = { left: limits.maxNodes ?? DEFAULT_TREE_LIMITS.maxNodes }

  async function walk(path: string, depth: number): Promise<FileNode[]> {
    if (depth >= maxDepth || budget.left <= 0) return []

    const entries = (await fs.readdirEntries(path)).filter((entry) => !isIgnoredName(entry.name))
    const nodes: FileNode[] = []

    for (const entry of entries) {
      if (budget.left <= 0) break
      budget.left -= 1

      const childPath = joinPath(path, entry.name)

      if (entry.type !== 'directory') {
        nodes.push({ path: childPath, name: entry.name, type: 'file' })
        continue
      }

      // eslint-disable-next-line no-await-in-loop -- 串行是刻意的：并发递归会把整棵子树同时挂起
      const children = await walk(childPath, depth + 1)
      nodes.push({ path: childPath, name: entry.name, type: 'directory', children, loaded: true })
    }

    return sortNodes(nodes)
  }

  return walk(normalizePath(root), 0)
}

/** 目录链上一层的 path，用于新建后自动展开父级 */
export function ancestorPaths(path: string): string[] {
  const segments = normalizePath(path).split('/').filter((segment) => segment.length > 0)
  const result: string[] = []
  let current = ''
  for (const segment of segments) {
    current = `${current}/${segment}`
    result.push(current)
  }
  return result
}
