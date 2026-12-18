import { onBeforeUnmount, onMounted, toValue, type MaybeRefOrGetter } from 'vue'
import { useEditor } from '@open-pencil/vue'

type StudioEditor = ReturnType<typeof useEditor>

export interface StudioShortcutItem {
  keys: string
  label: string
  group: 'selection' | 'boolean' | 'layout' | 'layer' | 'view'
}

export const STUDIO_SHORTCUTS: readonly StudioShortcutItem[] = [
  { keys: 'Ctrl + A', label: '全选当前页图层', group: 'selection' },
  { keys: 'Ctrl + Shift + A', label: '反选图层', group: 'selection' },
  { keys: 'Ctrl + D', label: '复制副本', group: 'selection' },
  { keys: 'Ctrl + G', label: '编组 (Group)', group: 'layout' },
  { keys: 'Ctrl + Shift + G', label: '取消编组 (Ungroup)', group: 'layout' },
  { keys: 'Ctrl + Alt + G', label: '框选为画板 (Frame)', group: 'layout' },
  { keys: 'Shift + A', label: '添加自动布局 (Auto Layout)', group: 'layout' },
  { keys: 'Ctrl + Alt + K', label: '创建组件 (Component)', group: 'layout' },
  { keys: 'Ctrl + Alt + U', label: '布尔合并 (Union)', group: 'boolean' },
  { keys: 'Ctrl + Alt + S', label: '布尔减去 (Subtract)', group: 'boolean' },
  { keys: 'Ctrl + Alt + I', label: '布尔交集 (Intersect)', group: 'boolean' },
  { keys: 'Ctrl + Alt + E', label: '布尔排除 (Exclude)', group: 'boolean' },
  { keys: 'Ctrl + E', label: '拼合路径 (Flatten)', group: 'boolean' },
  { keys: 'Ctrl + ] / [', label: '上移一层 / 下移一层', group: 'layer' },
  { keys: '] / [', label: '置顶 / 置底', group: 'layer' },
  { keys: 'Ctrl + Shift + L', label: '锁定 / 解锁', group: 'layer' },
  { keys: 'Ctrl + Shift + H', label: '隐藏 / 显示', group: 'layer' },
  { keys: 'Shift + 1 / 0 / 2', label: '适应画布 / 100% / 聚焦选中', group: 'view' },
]

export function isEditableTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false
  const tag = target.tagName
  if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return true
  return target.isContentEditable
}

export function selectAllOnPage(editor: StudioEditor): void {
  const children = editor.getChildren(editor.state.currentPageId).filter((node) => !node.locked && node.visible)
  editor.select(children.map((node) => node.id))
}

/**
 * 反选：若当前选中项都在同一个父容器内，则在该父容器的同级中反选；
 * 否则在当前页全部顶层可见未锁定图层中反选。
 */
export function invertSelectionOnPage(editor: StudioEditor): void {
  const currentIds = new Set(editor.state.selectedIds)
  const selectedNodes = editor.getSelectedNodes()
  const parentIds = new Set(selectedNodes.map((node) => node.parentId ?? editor.state.currentPageId))
  const scopeParentId = parentIds.size === 1 ? Array.from(parentIds)[0] : editor.state.currentPageId
  const candidates = editor
    .getChildren(scopeParentId)
    .filter((node) => !node.locked && node.visible && !currentIds.has(node.id))
  editor.select(candidates.map((node) => node.id))
}

export function toggleSelectedVisibility(editor: StudioEditor): void {
  const selected = editor.getSelectedNodes()
  if (selected.length === 0) return
  const anyVisible = selected.some((node) => node.visible)
  for (const node of selected) {
    editor.setNodeVisibility(node.id, !anyVisible)
  }
}

export function useStudioShortcuts(active: MaybeRefOrGetter<boolean> = true): void {
  const editor = useEditor()

  function onKeydown(event: KeyboardEvent) {
    if (!toValue(active) || isEditableTarget(event.target)) return
    const mod = event.ctrlKey || event.metaKey
    const key = event.key.toLowerCase()

    // 反选：Ctrl/Cmd + Shift + A
    if (mod && event.shiftKey && !event.altKey && key === 'a') {
      event.preventDefault()
      invertSelectionOnPage(editor)
      return
    }

    // 布尔运算组合键：Ctrl/Cmd + Alt + U / S / I / E
    if (mod && event.altKey && !event.shiftKey) {
      if (key === 'u') {
        event.preventDefault()
        editor.booleanOperationSelected('UNION')
        return
      }
      if (key === 's') {
        event.preventDefault()
        editor.booleanOperationSelected('SUBTRACT')
        return
      }
      if (key === 'i') {
        event.preventDefault()
        editor.booleanOperationSelected('INTERSECT')
        return
      }
      if (key === 'e') {
        event.preventDefault()
        editor.booleanOperationSelected('EXCLUDE')
        return
      }
      if (key === 'g') {
        event.preventDefault()
        editor.frameSelection()
        return
      }
      if (key === 'k') {
        event.preventDefault()
        editor.createComponentFromSelection()
        return
      }
    }

    // 拼合路径：Ctrl/Cmd + E
    if (mod && !event.shiftKey && !event.altKey && key === 'e') {
      event.preventDefault()
      editor.flattenSelected()
      return
    }

    // 编组 / 取消编组：Ctrl/Cmd + G / Ctrl/Cmd + Shift + G
    if (mod && !event.altKey && key === 'g') {
      event.preventDefault()
      if (event.shiftKey) editor.ungroupSelected()
      else editor.groupSelected()
      return
    }

    // 锁定 / 隐藏：Ctrl/Cmd + Shift + L / H
    if (mod && event.shiftKey && !event.altKey && key === 'l') {
      event.preventDefault()
      editor.toggleLock()
      return
    }
    if (mod && event.shiftKey && !event.altKey && key === 'h') {
      event.preventDefault()
      toggleSelectedVisibility(editor)
      return
    }

    // 自动布局：Shift + A
    if (!mod && event.shiftKey && !event.altKey && key === 'a') {
      event.preventDefault()
      editor.wrapInAutoLayout()
      return
    }

    // 图层层级：Ctrl + ] / [ 上下移一层；] / [ 置顶 / 置底
    if (key === ']' && !event.altKey && !event.shiftKey) {
      event.preventDefault()
      if (mod) editor.bringForward()
      else editor.bringToFront()
      return
    }
    if (key === '[' && !event.altKey && !event.shiftKey) {
      event.preventDefault()
      if (mod) editor.sendBackward()
      else editor.sendToBack()
      return
    }

    // 居中对齐：Alt + H / Alt + V
    if (!mod && event.altKey && !event.shiftKey && (key === 'h' || key === 'v')) {
      const ids = Array.from(editor.state.selectedIds)
      if (ids.length > 0) {
        event.preventDefault()
        editor.alignNodes(ids, key === 'h' ? 'horizontal' : 'vertical', 'center')
      }
    }
  }

  onMounted(() => {
    window.addEventListener('keydown', onKeydown)
  })

  onBeforeUnmount(() => {
    window.removeEventListener('keydown', onKeydown)
  })
}
