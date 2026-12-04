<script setup lang="ts">
import type { Component } from 'vue'
import { useEditor } from '@open-pencil/vue'
import { LayerTreeRoot } from '@open-pencil/vue/primitives/LayerTree'
import { PageListRoot } from '@open-pencil/vue/primitives/PageList'
import {
  ChevronRight,
  Circle,
  Eye,
  EyeOff,
  FileText,
  Frame,
  Lock,
  Plus,
  Redo2,
  Square,
  Star,
  Trash2,
  Type,
  Undo2,
  Unlock,
} from 'lucide-vue-next'

defineProps<{
  documentName: string
}>()

const editor = useEditor()

const LAYER_ICONS: Record<string, Component> = {
  FRAME: Frame,
  SECTION: Frame,
  RECTANGLE: Square,
  ELLIPSE: Circle,
  TEXT: Type,
  STAR: Star,
  POLYGON: Star,
  VECTOR: Star,
}

function layerIcon(type: string): Component {
  return LAYER_ICONS[type] ?? Square
}
</script>

<template>
  <aside class="flex w-56 shrink-0 flex-col border-e border-border bg-card select-none">
    <!-- 顶部文档标题 + 撤销重做 -->
    <div class="flex h-10 shrink-0 items-center justify-between gap-2 border-b border-border/70 px-3">
      <span class="truncate text-xs font-semibold text-foreground" :title="documentName">
        {{ documentName }}
      </span>
      <div class="flex shrink-0 items-center gap-0.5">
        <button
          type="button"
          class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
          title="Undo (Ctrl+Z)"
          @click="editor.undoAction()"
        >
          <Undo2 class="size-3.5" />
        </button>
        <button
          type="button"
          class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
          title="Redo (Ctrl+Shift+Z)"
          @click="editor.redoAction()"
        >
          <Redo2 class="size-3.5" />
        </button>
      </div>
    </div>

    <!-- Pages 区域（官方 PageListRoot） -->
    <div class="shrink-0 border-b border-border/70 px-2 py-2.5">
      <PageListRoot v-slot="{ pages, currentPageId, actions }">
        <div class="mb-1.5 flex items-center justify-between px-1.5">
          <span class="text-[11px] font-semibold tracking-wide text-muted-foreground">Pages</span>
          <button
            type="button"
            class="flex size-5 cursor-pointer items-center justify-center rounded text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
            title="Add page"
            @click="actions.add()"
          >
            <Plus class="size-3.5" />
          </button>
        </div>

        <div class="max-h-28 space-y-0.5 overflow-y-auto">
          <div
            v-for="page in pages"
            :key="page.id"
            class="group flex items-center gap-1 rounded-md px-2 py-1 text-xs transition-colors"
            :class="
              page.id === currentPageId
                ? 'bg-accent font-medium text-accent-foreground'
                : 'text-muted-foreground hover:bg-accent/60 hover:text-foreground'
            "
          >
            <button
              type="button"
              class="flex min-w-0 flex-1 cursor-pointer items-center gap-1.5 text-left"
              @click="actions.switch(page.id)"
            >
              <FileText class="size-3.5 shrink-0 opacity-70" />
              <span class="truncate">{{ page.name }}</span>
            </button>
            <button
              v-if="pages.length > 1"
              type="button"
              class="flex size-5 shrink-0 cursor-pointer items-center justify-center rounded opacity-0 transition-opacity group-hover:opacity-100 hover:bg-destructive/10 hover:text-destructive"
              title="Delete page"
              @click.stop="actions.delete(page.id)"
            >
              <Trash2 class="size-3" />
            </button>
          </div>
        </div>
      </PageListRoot>
    </div>

    <!-- Layers 区域（官方 LayerTreeRoot） -->
    <div class="flex min-h-0 flex-1 flex-col">
      <div class="flex h-8 shrink-0 items-center px-3.5">
        <span class="text-[11px] font-semibold tracking-wide text-muted-foreground">Layers</span>
      </div>

      <LayerTreeRoot v-slot="{ visibleRows, selectedIds, expanded, actions }">
        <div class="min-h-0 flex-1 space-y-0.5 overflow-y-auto px-2 pb-3">
          <div
            v-for="row in visibleRows"
            :key="row.node.id"
            class="group flex items-center gap-1 rounded-md py-1 pr-1 text-xs transition-colors"
            :class="
              selectedIds.has(row.node.id)
                ? 'bg-primary/15 font-medium text-foreground ring-1 ring-primary/30'
                : 'text-muted-foreground hover:bg-accent/60 hover:text-foreground'
            "
            :style="{ paddingLeft: `${row.level * 12 + 6}px` }"
          >
            <button
              v-if="row.hasChildren"
              type="button"
              class="flex size-4 shrink-0 cursor-pointer items-center justify-center rounded hover:bg-background/70"
              @click.stop="actions.toggleExpand(row.node.id)"
            >
              <ChevronRight
                class="size-3 transition-transform duration-150"
                :class="expanded.includes(row.node.id) ? 'rotate-90' : ''"
              />
            </button>
            <span v-else class="size-4 shrink-0" />

            <component :is="layerIcon(row.node.type)" class="size-3.5 shrink-0 opacity-70" />

            <button
              type="button"
              class="min-w-0 flex-1 cursor-pointer truncate text-left"
              @click="actions.select(row.node.id, $event.shiftKey)"
            >
              {{ row.node.name }}
            </button>

            <button
              type="button"
              class="flex size-5 shrink-0 cursor-pointer items-center justify-center rounded opacity-0 transition-opacity group-hover:opacity-100 hover:bg-background/80"
              :class="row.node.locked ? 'opacity-100 text-primary' : ''"
              @click.stop="editor.toggleNodeLock(row.node.id)"
            >
              <Lock v-if="row.node.locked" class="size-3" />
              <Unlock v-else class="size-3" />
            </button>

            <button
              type="button"
              class="flex size-5 shrink-0 cursor-pointer items-center justify-center rounded opacity-0 transition-opacity group-hover:opacity-100 hover:bg-background/80"
              :class="!row.node.visible ? 'opacity-100 text-muted-foreground/60' : ''"
              @click.stop="editor.toggleNodeVisibility(row.node.id)"
            >
              <Eye v-if="row.node.visible" class="size-3" />
              <EyeOff v-else class="size-3" />
            </button>
          </div>
        </div>
      </LayerTreeRoot>
    </div>
  </aside>
</template>
