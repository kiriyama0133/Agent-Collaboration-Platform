<script setup lang="ts">
import { inject } from 'vue'
import { TreeView, type TreeCollection } from '@ark-ui/vue/tree-view'
import { ChevronRight, File as FileIcon, FileCode, FileJson, FileText, Folder, FolderOpen, Loader2 } from 'lucide-vue-next'
import { useFileTreeDrag } from './useFileTreeDrag'
import { FILE_TREE_CONTEXT_KEY, type FileTreeNode } from './types'

const props = defineProps<{
  nodes: FileTreeNode[]
  collection: TreeCollection<FileTreeNode>
  /** 当前已展开目录集合：未展开目录绝不递归挂载子树 DOM */
  expandedSet: ReadonlySet<string>
  /** 正在按需拉取子项的目录路径集合 */
  loadingPaths?: ReadonlySet<string>
  /** 父级索引链，Ark 用它定位节点；缩进和键盘导航都依赖它 */
  indexPath: number[]
  draggable: boolean
}>()

const { dragging, dropTarget, start, over, leave, drop, end } = useFileTreeDrag()
const setContextNode = inject(FILE_TREE_CONTEXT_KEY, undefined)

const CODE_EXTENSIONS = new Set(['ts', 'tsx', 'js', 'jsx', 'vue', 'css', 'html', 'sh', 'py', 'cs', 'go', 'rs', 'sql'])

function iconFor(name: string) {
  const dot = name.lastIndexOf('.')
  const extension = dot > 0 ? name.slice(dot + 1).toLowerCase() : ''
  if (extension === 'json') return FileJson
  if (extension === 'md' || extension === 'txt') return FileText
  if (CODE_EXTENSIONS.has(extension)) return FileCode
  return FileIcon
}

/** 只给落点行标状态，其余行拿到 undefined 就不会渲染出 data-drop */
function dropState(node: FileTreeNode) {
  return dropTarget.value?.path === node.path ? dropTarget.value.position : undefined
}

const rowClass =
  'group flex w-full cursor-pointer items-center gap-1.5 rounded-md py-1 pe-2 ps-1 text-left outline-none transition-colors hover:bg-muted data-[selected]:bg-accent data-[selected]:text-accent-foreground data-[focus]:ring-2 data-[focus]:ring-ring/30 data-[dragging]:opacity-40 data-[drop=inside]:bg-accent data-[drop=inside]:ring-1 data-[drop=inside]:ring-ring/40 data-[drop=before]:shadow-[inset_0_2px_0_0_var(--color-ring)] data-[drop=after]:shadow-[inset_0_-2px_0_0_var(--color-ring)]'
</script>

<template>
  <template v-for="(node, index) in props.nodes" :key="node.path">
    <TreeView.NodeProvider :node="node" :index-path="[...props.indexPath, index]">
      <TreeView.Branch v-if="node.type === 'directory'">
        <TreeView.BranchControl
          :class="rowClass"
          :draggable="props.draggable ? 'true' : undefined"
          :data-dragging="dragging === node.path ? '' : undefined"
          :data-drop="dropState(node)"
          @contextmenu="setContextNode?.(node)"
          @dragstart="start(node, $event)"
          @dragover.prevent="over(node, $event)"
          @dragleave="leave(node)"
          @drop.prevent="drop(node, $event)"
          @dragend="end"
        >
          <Loader2
            v-if="props.loadingPaths?.has(node.path)"
            class="size-3.5 shrink-0 animate-spin text-muted-foreground"
          />
          <ChevronRight
            v-else
            class="size-3.5 shrink-0 text-muted-foreground transition-transform duration-150 group-data-[state=open]:rotate-90"
          />
          <Folder class="inline size-4 shrink-0 text-muted-foreground group-data-[state=open]:hidden" />
          <FolderOpen class="hidden size-4 shrink-0 text-muted-foreground group-data-[state=open]:inline" />
          <TreeView.BranchText class="truncate text-[13px]">{{ node.name }}</TreeView.BranchText>
        </TreeView.BranchControl>

        <!-- 仅在展开时才挂载子树 DOM，避免折叠态渲染上千个隐藏节点 -->
        <TreeView.BranchContent class="ps-3">
          <FileTreeNodes
            v-if="props.expandedSet.has(node.path) && (node.children?.length ?? 0) > 0"
            :nodes="node.children!"
            :collection="props.collection"
            :expanded-set="props.expandedSet"
            :loading-paths="props.loadingPaths"
            :index-path="[...props.indexPath, index]"
            :draggable="props.draggable"
          />
        </TreeView.BranchContent>
      </TreeView.Branch>

      <TreeView.Item
        v-else
        :class="rowClass"
        :draggable="props.draggable ? 'true' : undefined"
        :data-dragging="dragging === node.path ? '' : undefined"
        :data-drop="dropState(node)"
        @contextmenu="setContextNode?.(node)"
        @dragstart="start(node, $event)"
        @dragover.prevent="over(node, $event)"
        @dragleave="leave(node)"
        @drop.prevent="drop(node, $event)"
        @dragend="end"
      >
        <span class="size-3.5 shrink-0" />
        <component :is="iconFor(node.name)" class="size-4 shrink-0 text-muted-foreground" />
        <TreeView.ItemText class="truncate text-[13px]">{{ node.name }}</TreeView.ItemText>
      </TreeView.Item>
    </TreeView.NodeProvider>
  </template>
</template>
