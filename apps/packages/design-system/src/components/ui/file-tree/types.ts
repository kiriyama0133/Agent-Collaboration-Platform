import type { InjectionKey } from 'vue'

/** 文件树节点。path 在整棵树内唯一，同时作为 Ark TreeView 的节点 value。 */
export interface FileTreeNode {
  path: string
  name: string
  type: 'file' | 'directory'
  children?: FileTreeNode[]
  /** 懒加载标记：false/undefined 表示尚未读取子项 */
  loaded?: boolean
}

export interface FileTreeContextAction {
  action: string
  /** 右键点在节点上时为该节点；点在文件树空白区时为 null */
  node: FileTreeNode | null
}

export const FILE_TREE_CONTEXT_KEY: InjectionKey<(node: FileTreeNode | null) => void> =
  Symbol('file-tree-context-node')
