<script setup lang="ts">
import { computed, provide, ref, type HTMLAttributes } from 'vue'
import { Menu as ArkMenu } from '@ark-ui/vue/menu'
import {
  TreeView,
  createTreeCollection,
  type TreeCollection,
  type TreeViewSelectionChangeDetails,
} from '@ark-ui/vue/tree-view'
import { cn } from '../../../lib/utils'
import type { DropdownItem } from '../dropdown/types'
import FileTreeNodes from './FileTreeNodes.vue'
import { provideFileTreeDrag, type FileTreeMove } from './useFileTreeDrag'
import { FILE_TREE_CONTEXT_KEY, type FileTreeContextAction, type FileTreeNode } from './types'

interface Props {
  nodes: FileTreeNode[]
  /** 受控选中项，值为节点的 path */
  selectedPath?: string
  /** 受控展开项，值为目录的 path */
  expanded?: string[]
  /** 正在按需加载子项的目录路径集合 */
  loadingPaths?: ReadonlySet<string>
  /** 开启节点的拖拽移动，落点通过 move 事件交给调用方处理 */
  draggable?: boolean
  /** 右键菜单项生成器：node 为右键命中的文件/目录节点，null 表示点在空白区域 */
  contextMenuItems?: (node: FileTreeNode | null) => DropdownItem[]
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), { expanded: () => [], draggable: false })

const emit = defineEmits<{
  select: [node: FileTreeNode]
  move: [move: FileTreeMove]
  contextAction: [payload: FileTreeContextAction]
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
    // 目录节点即使尚未懒加载 children 也返回空数组，保证被识别为可展开分支
    nodeToChildren: (node) => node.children ?? [],
  })
)

const expandedSet = computed(() => new Set(props.expanded))

const selectedValue = computed(() => (props.selectedPath ? [props.selectedPath] : []))

// 拖拽状态必须由树的根持有，递归节点 inject 同一份，否则会同时亮起多个落点
provideFileTreeDrag((move) => emit('move', move))

// 右键命中节点：捕获阶段先清零，再由具体节点冒泡阶段回写，整棵树只需一份 Menu.Root
const contextNode = ref<FileTreeNode | null>(null)
provide(FILE_TREE_CONTEXT_KEY, (node) => {
  contextNode.value = node
})

const activeContextItems = computed<DropdownItem[]>(() =>
  props.contextMenuItems ? props.contextMenuItems(contextNode.value) : []
)

function onTreeContextCapture() {
  contextNode.value = null
}

function onContextSelect(details: { value: string }) {
  emit('contextAction', { action: details.value, node: contextNode.value })
}

function onSelectionChange(details: TreeViewSelectionChangeDetails<FileTreeNode>) {
  emit('update:selectedPath', details.selectedValue[0])
  const node = details.selectedNodes[0]
  if (node) emit('select', node)
}

function onExpandedChange(value: string[]) {
  emit('update:expanded', value)
}

function menuItemClass(item: DropdownItem) {
  return cn(
    'flex cursor-pointer items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-[13px] outline-none transition-colors',
    'data-[highlighted]:bg-accent data-[highlighted]:text-accent-foreground',
    'data-[disabled]:pointer-events-none data-[disabled]:opacity-45',
    item.danger && 'text-destructive data-[highlighted]:bg-destructive/10 data-[highlighted]:text-destructive'
  )
}
</script>

<template>
  <ArkMenu.Root v-if="props.contextMenuItems" @select="onContextSelect">
    <ArkMenu.ContextTrigger as-child>
      <TreeView.Root
        :collection="collection"
        :selected-value="selectedValue"
        :expanded-value="props.expanded"
        selection-mode="single"
        :class="cn('flex min-h-full flex-col text-sm', props.class)"
        @contextmenu.capture="onTreeContextCapture"
        @selection-change="onSelectionChange"
        @update:expanded-value="onExpandedChange"
      >
        <TreeView.Tree class="flex flex-col gap-px outline-none">
          <FileTreeNodes
            :nodes="props.nodes"
            :collection="collection"
            :expanded-set="expandedSet"
            :loading-paths="props.loadingPaths"
            :index-path="[]"
            :draggable="props.draggable"
          />
        </TreeView.Tree>
      </TreeView.Root>
    </ArkMenu.ContextTrigger>

    <Teleport to="body">
      <ArkMenu.Positioner class="z-50">
        <ArkMenu.Content
          v-if="activeContextItems.length > 0"
          class="min-w-40 animate-dropdown-in rounded-xl border border-border bg-popover p-1 text-popover-foreground shadow-lg outline-none"
        >
          <template v-for="item in activeContextItems" :key="item.value">
            <ArkMenu.Separator v-if="item.separatorBefore" class="my-1 h-px bg-border" />
            <ArkMenu.Item :value="item.value" :disabled="item.disabled" :class="menuItemClass(item)">
              <component :is="item.icon" v-if="item.icon" class="size-3.5 shrink-0" />
              <span class="truncate">{{ item.label }}</span>
            </ArkMenu.Item>
          </template>
        </ArkMenu.Content>
      </ArkMenu.Positioner>
    </Teleport>
  </ArkMenu.Root>

  <TreeView.Root
    v-else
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
        :expanded-set="expandedSet"
        :loading-paths="props.loadingPaths"
        :index-path="[]"
        :draggable="props.draggable"
      />
    </TreeView.Tree>
  </TreeView.Root>
</template>
