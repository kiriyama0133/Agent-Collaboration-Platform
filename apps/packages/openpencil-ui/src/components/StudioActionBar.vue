<script setup lang="ts">
import { computed } from 'vue'
import { ArkPopover } from '@agent/design-system'
import { useEditor } from '@open-pencil/vue'
import {
  ArrowDownToLine,
  ArrowUpToLine,
  Combine,
  Component as ComponentIcon,
  Copy,
  Diff,
  Eye,
  EyeOff,
  FlipHorizontal,
  Frame,
  Group,
  Keyboard,
  Layers,
  LayoutGrid,
  Lock,
  Redo2,
  Undo2,
  Ungroup,
  Unlock,
} from 'lucide-vue-next'
import {
  invertSelectionOnPage,
  selectAllOnPage,
  STUDIO_SHORTCUTS,
  toggleSelectedVisibility,
} from '../composables/useStudioShortcuts'

const editor = useEditor()

const selectedCount = computed(() => {
  void editor.state.sceneVersion
  return editor.state.selectedIds.size
})

const hasSelection = computed(() => selectedCount.value > 0)
const hasMultiSelection = computed(() => selectedCount.value >= 2)
const canUngroup = computed(() => {
  void editor.state.sceneVersion
  return editor.canUngroupSelection()
})

const isAnyLocked = computed(() => {
  void editor.state.sceneVersion
  return editor.getSelectedNodes().some((node) => node.locked)
})

const isAnyVisible = computed(() => {
  void editor.state.sceneVersion
  return editor.getSelectedNodes().some((node) => node.visible)
})

const btnClass =
  'flex h-7 w-7 cursor-pointer items-center justify-center rounded-lg text-muted-foreground transition-colors hover:bg-accent hover:text-foreground disabled:pointer-events-none disabled:opacity-35'
</script>

<template>
  <div
    class="pointer-events-auto flex items-center gap-0.5 rounded-xl border border-border/80 bg-card/92 px-1.5 py-1 shadow-md backdrop-blur-md select-none"
  >
    <!-- 撤销 / 重做 -->
    <button type="button" :class="btnClass" title="撤销 (Ctrl+Z)" @click="editor.undoAction()">
      <Undo2 class="size-3.5" />
    </button>
    <button type="button" :class="btnClass" title="重做 (Ctrl+Shift+Z)" @click="editor.redoAction()">
      <Redo2 class="size-3.5" />
    </button>

    <div class="mx-1 h-4 w-px bg-border/80" />

    <!-- 选择：全选 / 反选 -->
    <button type="button" :class="btnClass" title="全选 (Ctrl+A)" @click="selectAllOnPage(editor)">
      <Layers class="size-3.5" />
    </button>
    <button type="button" :class="btnClass" title="反选 (Ctrl+Shift+A)" @click="invertSelectionOnPage(editor)">
      <FlipHorizontal class="size-3.5" />
    </button>

    <div class="mx-1 h-4 w-px bg-border/80" />

    <!-- 容器与编组 -->
    <button type="button" :class="btnClass" :disabled="!hasSelection" title="编组 (Ctrl+G)" @click="editor.groupSelected()">
      <Group class="size-3.5" />
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!canUngroup"
      title="取消编组 (Ctrl+Shift+G)"
      @click="editor.ungroupSelected()"
    >
      <Ungroup class="size-3.5" />
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasSelection"
      title="框选为画板 (Ctrl+Alt+G)"
      @click="editor.frameSelection()"
    >
      <Frame class="size-3.5" />
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasSelection"
      title="添加自动布局 (Shift+A)"
      @click="editor.wrapInAutoLayout()"
    >
      <LayoutGrid class="size-3.5" />
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasSelection"
      title="创建组件 (Ctrl+Alt+K)"
      @click="editor.createComponentFromSelection()"
    >
      <ComponentIcon class="size-3.5" />
    </button>

    <div class="mx-1 h-4 w-px bg-border/80" />

    <!-- 布尔运算（合并 / 减去 / 交集 / 排除 / 拼合） -->
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasMultiSelection"
      title="布尔合并 Union (Ctrl+Alt+U)"
      @click="editor.booleanOperationSelected('UNION')"
    >
      <svg class="size-3.5" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4">
        <path d="M2.5 2.5h7v3h4v8h-7v-3h-4v-8z" fill="currentColor" fill-opacity="0.2" />
      </svg>
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasMultiSelection"
      title="布尔减去 Subtract (Ctrl+Alt+S)"
      @click="editor.booleanOperationSelected('SUBTRACT')"
    >
      <svg class="size-3.5" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4">
        <rect x="2.5" y="2.5" width="7" height="7" rx="0.8" fill="currentColor" fill-opacity="0.25" />
        <rect x="6.5" y="6.5" width="7" height="7" rx="0.8" stroke-dasharray="2 1.5" />
      </svg>
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasMultiSelection"
      title="布尔交集 Intersect (Ctrl+Alt+I)"
      @click="editor.booleanOperationSelected('INTERSECT')"
    >
      <svg class="size-3.5" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4">
        <rect x="2.5" y="2.5" width="7" height="7" rx="0.8" stroke-dasharray="2 1.5" />
        <rect x="6.5" y="6.5" width="7" height="7" rx="0.8" stroke-dasharray="2 1.5" />
        <rect x="6.5" y="6.5" width="3" height="3" fill="currentColor" />
      </svg>
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasMultiSelection"
      title="布尔排除 Exclude (Ctrl+Alt+E)"
      @click="editor.booleanOperationSelected('EXCLUDE')"
    >
      <svg class="size-3.5" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.4">
        <rect x="2.5" y="2.5" width="7" height="7" rx="0.8" fill="currentColor" fill-opacity="0.25" />
        <rect x="6.5" y="6.5" width="7" height="7" rx="0.8" fill="currentColor" fill-opacity="0.25" />
        <rect x="6.5" y="6.5" width="3" height="3" fill="var(--card)" />
      </svg>
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasSelection"
      title="拼合路径 Flatten (Ctrl+E)"
      @click="editor.flattenSelected()"
    >
      <Combine class="size-3.5" />
    </button>

    <div class="mx-1 h-4 w-px bg-border/80" />

    <!-- 层级与状态 -->
    <button type="button" :class="btnClass" :disabled="!hasSelection" title="置顶 (])" @click="editor.bringToFront()">
      <ArrowUpToLine class="size-3.5" />
    </button>
    <button type="button" :class="btnClass" :disabled="!hasSelection" title="置底 ([)" @click="editor.sendToBack()">
      <ArrowDownToLine class="size-3.5" />
    </button>
    <button type="button" :class="btnClass" :disabled="!hasSelection" title="复制副本 (Ctrl+D)" @click="editor.duplicateSelected()">
      <Copy class="size-3.5" />
    </button>
    <button type="button" :class="btnClass" :disabled="!hasSelection" title="锁定 / 解锁 (Ctrl+Shift+L)" @click="editor.toggleLock()">
      <Unlock v-if="isAnyLocked" class="size-3.5 text-primary" />
      <Lock v-else class="size-3.5" />
    </button>
    <button
      type="button"
      :class="btnClass"
      :disabled="!hasSelection"
      title="显示 / 隐藏 (Ctrl+Shift+H)"
      @click="toggleSelectedVisibility(editor)"
    >
      <Eye v-if="isAnyVisible" class="size-3.5" />
      <EyeOff v-else class="size-3.5 opacity-60" />
    </button>

    <div class="mx-1 h-4 w-px bg-border/80" />

    <!-- 快捷键速查表 -->
    <ArkPopover.Root :positioning="{ placement: 'bottom-end', gutter: 8 }">
      <ArkPopover.Trigger as-child>
        <button type="button" :class="btnClass" title="快捷键一览">
          <Keyboard class="size-3.5" />
        </button>
      </ArkPopover.Trigger>
      <ArkPopover.Positioner class="z-50">
        <ArkPopover.Content
          class="w-72 rounded-xl border border-border bg-popover p-2.5 text-popover-foreground shadow-lg outline-none"
        >
          <div class="mb-2 flex items-center gap-1.5 border-b border-border/70 pb-1.5 text-xs font-semibold">
            <Diff class="size-3.5 text-primary" />
            <span>OpenPencil 快捷键</span>
          </div>
          <div class="max-h-72 space-y-1 overflow-y-auto pe-1">
            <div
              v-for="item in STUDIO_SHORTCUTS"
              :key="item.keys"
              class="flex items-center justify-between gap-2 rounded-md px-1.5 py-1 text-[11px] hover:bg-accent/50"
            >
              <span class="text-foreground/85">{{ item.label }}</span>
              <kbd class="shrink-0 rounded border border-border bg-muted px-1.5 py-0.5 font-mono text-[10px] text-muted-foreground">
                {{ item.keys }}
              </kbd>
            </div>
          </div>
        </ArkPopover.Content>
      </ArkPopover.Positioner>
    </ArkPopover.Root>
  </div>
</template>
