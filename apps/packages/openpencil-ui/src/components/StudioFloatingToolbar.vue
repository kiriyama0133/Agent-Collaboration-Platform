<script setup lang="ts">
import type { Component } from 'vue'
import type { EditorToolDef, Tool } from '@open-pencil/core'
import {
  ToolbarRoot,
  isToolbarToolActive,
} from '@open-pencil/vue/primitives/Toolbar'
import {
  ChevronUp,
  Circle,
  Frame,
  Hand,
  MessageSquare,
  Minus,
  MousePointer2,
  PenTool,
  Pencil,
  Pentagon,
  Pipette,
  Scaling,
  Square,
  Star,
  StickyNote,
  Type,
} from 'lucide-vue-next'
import StudioIconPicker from './StudioIconPicker.vue'

const TOOL_ICONS: Partial<Record<Tool, Component>> = {
  SELECT: MousePointer2,
  HAND: Hand,
  FRAME: Frame,
  SECTION: Frame,
  RECTANGLE: Square,
  ELLIPSE: Circle,
  LINE: Minus,
  POLYGON: Pentagon,
  STAR: Star,
  PEN: PenTool,
  PENCIL: Pencil,
  TEXT: Type,
  STICKY: StickyNote,
  COMMENT: MessageSquare,
  EYEDROPPER: Pipette,
  SCALE: Scaling,
}

const TOOL_LABELS: Partial<Record<Tool, string>> = {
  SELECT: 'Move',
  HAND: 'Hand',
  FRAME: 'Frame',
  SECTION: 'Section',
  RECTANGLE: 'Rectangle',
  ELLIPSE: 'Ellipse',
  LINE: 'Line',
  POLYGON: 'Polygon',
  STAR: 'Star',
  PEN: 'Pen',
  PENCIL: 'Pencil',
  TEXT: 'Text',
  STICKY: 'Sticky',
  COMMENT: 'Comment',
  EYEDROPPER: 'Eyedropper',
  SCALE: 'Scale',
}

function iconOf(tool: Tool): Component {
  return TOOL_ICONS[tool] ?? Square
}

function displayToolOf(
  def: EditorToolDef,
  flyoutSelections?: Map<Tool, Tool> | null
): Tool {
  return flyoutSelections?.get?.(def.key) ?? def.key
}
</script>

<template>
  <ToolbarRoot v-slot="{ tools, activeTool, flyoutSelections, expandedFlyout, actions }" default-side="bottom">
    <div
      class="pointer-events-auto flex items-center gap-0.5 rounded-2xl border border-border/80 bg-card/95 p-1.5 shadow-xl shadow-black/15 backdrop-blur-md"
    >
      <div
        v-for="toolDef in tools"
        :key="toolDef.key"
        class="relative flex items-center"
      >
        <button
          type="button"
          class="flex h-8 cursor-pointer items-center justify-center rounded-xl transition-all duration-150"
          :class="[
            toolDef.flyout?.length ? 'w-8 rounded-e-md' : 'w-8',
            isToolbarToolActive(toolDef, activeTool)
              ? 'bg-primary text-primary-foreground shadow-sm'
              : 'text-muted-foreground hover:bg-accent hover:text-accent-foreground',
          ]"
          :title="
            toolDef.shortcut
              ? `${TOOL_LABELS[displayToolOf(toolDef, flyoutSelections)] ?? toolDef.label} (${toolDef.shortcut})`
              : (TOOL_LABELS[displayToolOf(toolDef, flyoutSelections)] ?? toolDef.label)
          "
          @click="actions.setTool(displayToolOf(toolDef, flyoutSelections))"
        >
          <component :is="iconOf(displayToolOf(toolDef, flyoutSelections))" class="size-4" />
        </button>

        <button
          v-if="toolDef.flyout?.length"
          type="button"
          class="flex h-8 w-4 cursor-pointer items-center justify-center rounded-e-xl text-muted-foreground/80 transition-colors hover:bg-accent hover:text-accent-foreground"
          :class="
            isToolbarToolActive(toolDef, activeTool)
              ? 'bg-primary/90 text-primary-foreground hover:bg-primary'
              : ''
          "
          @click.stop="actions.toggleFlyout(toolDef.key)"
        >
          <ChevronUp class="size-2.5" />
        </button>

        <!-- Flyout 子工具菜单 -->
        <div
          v-if="toolDef.flyout?.length && expandedFlyout === toolDef.key"
          class="absolute bottom-full left-0 z-50 mb-2 min-w-36 rounded-xl border border-border bg-popover p-1 text-popover-foreground shadow-xl"
        >
          <button
            v-for="subTool in toolDef.flyout"
            :key="subTool"
            type="button"
            class="flex w-full cursor-pointer items-center gap-2 rounded-lg px-2.5 py-1.5 text-xs transition-colors"
            :class="
              activeTool === subTool
                ? 'bg-primary text-primary-foreground'
                : 'text-popover-foreground hover:bg-accent hover:text-accent-foreground'
            "
            @click="actions.setTool(subTool)"
          >
            <component :is="iconOf(subTool)" class="size-3.5 shrink-0" />
            <span class="truncate">{{ TOOL_LABELS[subTool] ?? subTool }}</span>
          </button>
        </div>
      </div>

      <span class="mx-1 h-4 w-px bg-border/80" aria-hidden="true" />
      <StudioIconPicker />
    </div>
  </ToolbarRoot>
</template>
