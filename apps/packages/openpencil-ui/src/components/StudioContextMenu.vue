<script setup lang="ts">
import { computed } from 'vue'
import { ArkMenu } from '@agent/design-system'
import { useEditor } from '@open-pencil/vue'
import {
  invertSelectionOnPage,
  selectAllOnPage,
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

function onSelect(details: { value: string }) {
  switch (details.value) {
    case 'duplicate':
      editor.duplicateSelected()
      break
    case 'delete':
      editor.deleteSelected()
      break
    case 'group':
      editor.groupSelected()
      break
    case 'ungroup':
      editor.ungroupSelected()
      break
    case 'frame':
      editor.frameSelection()
      break
    case 'auto-layout':
      editor.wrapInAutoLayout()
      break
    case 'component':
      editor.createComponentFromSelection()
      break
    case 'union':
      editor.booleanOperationSelected('UNION')
      break
    case 'subtract':
      editor.booleanOperationSelected('SUBTRACT')
      break
    case 'intersect':
      editor.booleanOperationSelected('INTERSECT')
      break
    case 'exclude':
      editor.booleanOperationSelected('EXCLUDE')
      break
    case 'flatten':
      editor.flattenSelected()
      break
    case 'front':
      editor.bringToFront()
      break
    case 'forward':
      editor.bringForward()
      break
    case 'backward':
      editor.sendBackward()
      break
    case 'back':
      editor.sendToBack()
      break
    case 'select-all':
      selectAllOnPage(editor)
      break
    case 'invert-selection':
      invertSelectionOnPage(editor)
      break
    case 'toggle-lock':
      editor.toggleLock()
      break
    case 'toggle-visibility':
      toggleSelectedVisibility(editor)
      break
    default:
      break
  }
}

const itemClass =
  'flex cursor-pointer items-center justify-between gap-4 rounded-md px-2.5 py-1.5 text-xs text-popover-foreground outline-none transition-colors data-[highlighted]:bg-accent data-[highlighted]:text-accent-foreground data-[disabled]:pointer-events-none data-[disabled]:opacity-40'
const kbdClass = 'font-mono text-[10px] text-muted-foreground'
</script>

<template>
  <ArkMenu.Root @select="onSelect">
    <ArkMenu.ContextTrigger as-child>
      <div class="relative h-full w-full">
        <slot />
      </div>
    </ArkMenu.ContextTrigger>

    <ArkMenu.Positioner class="z-50">
      <ArkMenu.Content
        class="min-w-52 rounded-xl border border-border bg-popover p-1 text-popover-foreground shadow-lg outline-none select-none"
      >
        <ArkMenu.Item value="duplicate" :disabled="!hasSelection" :class="itemClass">
          <span>复制副本</span>
          <span :class="kbdClass">Ctrl+D</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="delete" :disabled="!hasSelection" :class="[itemClass, 'text-destructive data-[highlighted]:text-destructive']">
          <span>删除</span>
          <span :class="kbdClass">Del</span>
        </ArkMenu.Item>

        <ArkMenu.Separator class="my-1 h-px bg-border/70" />

        <ArkMenu.Item value="group" :disabled="!hasSelection" :class="itemClass">
          <span>编组</span>
          <span :class="kbdClass">Ctrl+G</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="ungroup" :disabled="!canUngroup" :class="itemClass">
          <span>取消编组</span>
          <span :class="kbdClass">Ctrl+Shift+G</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="frame" :disabled="!hasSelection" :class="itemClass">
          <span>框选为画板</span>
          <span :class="kbdClass">Ctrl+Alt+G</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="auto-layout" :disabled="!hasSelection" :class="itemClass">
          <span>添加自动布局</span>
          <span :class="kbdClass">Shift+A</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="component" :disabled="!hasSelection" :class="itemClass">
          <span>创建组件</span>
          <span :class="kbdClass">Ctrl+Alt+K</span>
        </ArkMenu.Item>

        <ArkMenu.Separator class="my-1 h-px bg-border/70" />

        <ArkMenu.Item value="union" :disabled="!hasMultiSelection" :class="itemClass">
          <span>布尔合并 (Union)</span>
          <span :class="kbdClass">Ctrl+Alt+U</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="subtract" :disabled="!hasMultiSelection" :class="itemClass">
          <span>布尔减去 (Subtract)</span>
          <span :class="kbdClass">Ctrl+Alt+S</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="intersect" :disabled="!hasMultiSelection" :class="itemClass">
          <span>布尔交集 (Intersect)</span>
          <span :class="kbdClass">Ctrl+Alt+I</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="exclude" :disabled="!hasMultiSelection" :class="itemClass">
          <span>布尔排除 (Exclude)</span>
          <span :class="kbdClass">Ctrl+Alt+E</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="flatten" :disabled="!hasSelection" :class="itemClass">
          <span>拼合路径 (Flatten)</span>
          <span :class="kbdClass">Ctrl+E</span>
        </ArkMenu.Item>

        <ArkMenu.Separator class="my-1 h-px bg-border/70" />

        <ArkMenu.Item value="front" :disabled="!hasSelection" :class="itemClass">
          <span>置于顶层</span>
          <span :class="kbdClass">]</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="forward" :disabled="!hasSelection" :class="itemClass">
          <span>上移一层</span>
          <span :class="kbdClass">Ctrl+]</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="backward" :disabled="!hasSelection" :class="itemClass">
          <span>下移一层</span>
          <span :class="kbdClass">Ctrl+[</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="back" :disabled="!hasSelection" :class="itemClass">
          <span>置于底层</span>
          <span :class="kbdClass">[</span>
        </ArkMenu.Item>

        <ArkMenu.Separator class="my-1 h-px bg-border/70" />

        <ArkMenu.Item value="select-all" :class="itemClass">
          <span>全选</span>
          <span :class="kbdClass">Ctrl+A</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="invert-selection" :class="itemClass">
          <span>反选</span>
          <span :class="kbdClass">Ctrl+Shift+A</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="toggle-lock" :disabled="!hasSelection" :class="itemClass">
          <span>锁定 / 解锁</span>
          <span :class="kbdClass">Ctrl+Shift+L</span>
        </ArkMenu.Item>
        <ArkMenu.Item value="toggle-visibility" :disabled="!hasSelection" :class="itemClass">
          <span>隐藏 / 显示</span>
          <span :class="kbdClass">Ctrl+Shift+H</span>
        </ArkMenu.Item>
      </ArkMenu.Content>
    </ArkMenu.Positioner>
  </ArkMenu.Root>
</template>
