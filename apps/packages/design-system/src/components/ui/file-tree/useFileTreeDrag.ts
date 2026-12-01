import { inject, provide, ref, type InjectionKey, type Ref } from 'vue'
import type { FileTreeNode } from './types'

/** 落点语义：夹在同级之间（before/after）还是放进目录里（inside） */
export type FileDropPosition = 'before' | 'after' | 'inside'

export interface FileTreeMove {
  source: FileTreeNode
  target: FileTreeNode
  position: FileDropPosition
}

interface DropTarget {
  path: string
  position: FileDropPosition
}

export interface FileTreeDrag {
  /** 正在拖的节点 path，用来给源行降透明度 */
  dragging: Ref<string | undefined>
  /** 当前落点，用来画插入线/高亮 */
  dropTarget: Ref<DropTarget | undefined>
  start(node: FileTreeNode, event: DragEvent): void
  over(node: FileTreeNode, event: DragEvent): void
  leave(node: FileTreeNode): void
  drop(node: FileTreeNode, event: DragEvent): void
  end(): void
}

const KEY: InjectionKey<FileTreeDrag> = Symbol('file-tree-drag')

// 不 setData 的话 Firefox 根本不会开始拖拽，所以即使读不到也要写
const MIME = 'text/plain'

/**
 * 拖拽状态挂在树的根上，递归节点通过 inject 共用一份——
 * 落点提示必须全树唯一，每个节点各存一份会同时亮起多行。
 */
export function provideFileTreeDrag(onMove: (move: FileTreeMove) => void): FileTreeDrag {
  const dragging = ref<string>()
  const dropTarget = ref<DropTarget>()
  // 递归组件里 ref 拿不到跨层级的源节点，用一个普通变量记住
  let source: FileTreeNode | undefined

  function start(node: FileTreeNode, event: DragEvent) {
    source = node
    dragging.value = node.path
    dropTarget.value = undefined

    if (event.dataTransfer) {
      event.dataTransfer.setData(MIME, node.path)
      event.dataTransfer.effectAllowed = 'move'
    }
  }

  function over(node: FileTreeNode, event: DragEvent) {
    if (!source) return

    const position = positionFor(node, event)
    const accepted = canDrop(source, node, position)

    // dropEffect 决定光标是「可放」还是「禁止」，比落点高亮更早给出反馈
    if (event.dataTransfer) event.dataTransfer.dropEffect = accepted ? 'move' : 'none'
    dropTarget.value = accepted ? { path: node.path, position } : undefined
  }

  function leave(node: FileTreeNode) {
    if (dropTarget.value?.path === node.path) dropTarget.value = undefined
  }

  function drop(node: FileTreeNode, event: DragEvent) {
    const moving = source
    const position = positionFor(node, event)

    clear()

    if (moving && canDrop(moving, node, position)) {
      onMove({ source: moving, target: node, position })
    }
  }

  function end() {
    clear()
  }

  function clear() {
    source = undefined
    dragging.value = undefined
    dropTarget.value = undefined
  }

  const drag: FileTreeDrag = { dragging, dropTarget, start, over, leave, drop, end }
  provide(KEY, drag)

  return drag
}

export function useFileTreeDrag(): FileTreeDrag {
  const drag = inject(KEY)

  if (!drag) throw new Error('FileTreeNodes 必须在 FileTree 内部使用')
  return drag
}

/**
 * 目录行拆三段：上下各 1/4 当作同级插入，中间一半当作「放进这个目录」。
 * 文件行没有「内部」，按中线对半分。
 */
function positionFor(node: FileTreeNode, event: DragEvent): FileDropPosition {
  const element = event.currentTarget as HTMLElement | null
  if (!element) return node.type === 'directory' ? 'inside' : 'after'

  const rect = element.getBoundingClientRect()
  const ratio = rect.height > 0 ? (event.clientY - rect.top) / rect.height : 0.5

  if (node.type !== 'directory') return ratio < 0.5 ? 'before' : 'after'
  if (ratio < 0.25) return 'before'
  if (ratio > 0.75) return 'after'
  return 'inside'
}

function canDrop(source: FileTreeNode, target: FileTreeNode, position: FileDropPosition): boolean {
  if (source.path === target.path) return false

  // 把目录拖进自己的子树会成环
  if (target.path.startsWith(`${source.path}/`)) return false

  return position === 'inside' ? target.type === 'directory' : true
}
