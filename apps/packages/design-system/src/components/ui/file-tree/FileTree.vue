<script setup lang="ts">
import { computed, type HTMLAttributes } from 'vue'
import { TreeView, createTreeCollection, type TreeCollection, type TreeViewSelectionChangeDetails } from '@ark-ui/vue/tree-view'
import { cn } from '../../../lib/utils'
import FileTreeNodes from './FileTreeNodes.vue'
import { provideFileTreeDrag, type FileTreeMove } from './useFileTreeDrag'
import type { FileTreeNode } from './types'

interface Props {
  nodes: FileTreeNode[]
  /** 受控选中项，值为节点的 path */
  selectedPath?: string
  /** 受控展开项，值为目录的 path */
  expanded?: string[]
  /** 开启节点的拖拽移动，落点通过 move 事件交给调用方处理 */
  draggable?: boolean
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), { expanded: () => [], draggable: false })

const emit = defineEmits<{
  select: [node: FileTreeNode]
  move: [move: FileTreeMove]
  'update:selectedPath': [path: string | undefined]
  'update:expanded': [paths: string[]]
}>()

/**
 * Ark 必须有一个根节点，但界面上不渲染它。
 * nodeToValue / nodeToString 之外全部走默认实现（默认按 children 取子节点），
 * 所以自带的节点结构不需要额外适配。
 */
const collection = computed<TreeCollection<FileTreeNode>>(() =>
  createTreeCollection<FileTreeNode>({
    rootNode: { path: '', name: '', type: 'directory', children: props.nodes },
    nodeToValue: (node) => node.path,
    nodeToString: (node) => node.name,
  })
)

const selectedValue = computed(() => (props.selectedPath ? [props.selectedPath] : []))

// 拖拽状态必须由树的根持有，递归节点 inject 同一份，否则会同时亮起多个落点
provideFileTreeDrag((move) => emit('move', move))

function onSelectionChange(details: TreeViewSelectionChangeDetails<FileTreeNode>) {
  emit('update:selectedPath', details.selectedValue[0])
  const node = details.selectedNodes[0]
  if (node) emit('select', node)
}

function onExpandedChange(value: string[]) {
  emit('update:expanded', value)
}
</script>

<template>
  <TreeView.Root
    :collection="collection"
    :selected-value="selectedValue"
    :expanded-value="props.expanded"
    selection-mode="single"
    :class="cn('flex min-h-0 flex-col text-sm', props.class)"
    @selection-change="onSelectionChange"
    @update:expanded-value="onExpandedChange"
  >
    <TreeView.Tree class="flex flex-col gap-px outline-none">
      <FileTreeNodes
        :nodes="props.nodes"
        :collection="collection"
        :index-path="[]"
        :draggable="props.draggable"
      />
    </TreeView.Tree>
  </TreeView.Root>
</template>
