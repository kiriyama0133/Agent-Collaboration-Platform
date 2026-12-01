/** 文件树节点。path 在整棵树内唯一，同时作为 Ark TreeView 的节点 value。 */
export interface FileTreeNode {
  path: string
  name: string
  type: 'file' | 'directory'
  children?: FileTreeNode[]
}
