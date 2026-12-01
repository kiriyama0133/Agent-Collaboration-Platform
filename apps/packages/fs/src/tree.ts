import type { FileSystem } from './contract'
import { joinPath, normalizePath } from './paths'

export interface FileNode {
  path: string
  name: string
  type: 'file' | 'directory'
  children?: FileNode[]
}

function sortNodes(nodes: FileNode[]): FileNode[] {
  return nodes.toSorted((left, right) => {
    if (left.type !== right.type) return left.type === 'directory' ? -1 : 1
    return left.name.localeCompare(right.name, 'zh-Hans-CN', { numeric: true })
  })
}

/**
 * 递归读出一棵目录树。
 * 端口没有批量 stat，只能逐个 isDir；目录层级浅、文件量小的时候这样最简单。
 */
export async function readTree(fs: FileSystem, root = '/'): Promise<FileNode[]> {
  const path = normalizePath(root)
  const names = await fs.readdir(path)
  const nodes = await Promise.all(
    names.map(async (name): Promise<FileNode> => {
      const childPath = joinPath(path, name)
      return (await fs.isDir(childPath))
        ? { path: childPath, name, type: 'directory', children: await readTree(fs, childPath) }
        : { path: childPath, name, type: 'file' }
    })
  )
  return sortNodes(nodes)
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
