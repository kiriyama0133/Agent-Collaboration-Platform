<script setup lang="ts">
import { computed, ref } from 'vue'
import { Button } from '@agent/design-system'
import { useEditor } from '@open-pencil/vue'
import { AppearanceControlsRoot } from '@open-pencil/vue/primitives/AppearanceControls'
import { FillRoot, FillSwatch } from '@open-pencil/vue/primitives/Fill'
import { LayoutControlsRoot } from '@open-pencil/vue/primitives/LayoutControls'
import { PositionControlsRoot } from '@open-pencil/vue/primitives/PositionControls'
import {
  AlignCenter,
  AlignCenterHorizontal,
  AlignCenterVertical,
  AlignEndHorizontal,
  AlignEndVertical,
  AlignHorizontalSpaceAround,
  AlignLeft,
  AlignRight,
  AlignStartHorizontal,
  AlignStartVertical,
  AlignVerticalSpaceAround,
  ArrowDown,
  ArrowRight,
  Code2,
  Copy,
  Download,
  Eye,
  EyeOff,
  FlipHorizontal2,
  FlipVertical2,
  Image as ImageIcon,
  Lock,
  Minus,
  Plus,
  Sparkles,
  Trash2,
  Unlock,
  Upload,
} from 'lucide-vue-next'
import StudioInput from './StudioInput.vue'
import StudioSection from './StudioSection.vue'

const props = defineProps<{
  svgPreview?: string
}>()

const emit = defineEmits<{
  importFig: [file: File]
  exportFig: []
  exportSvg: []
  exportPng: []
  copySvg: []
}>()

const editor = useEditor()
const activeTab = ref<'design' | 'code' | 'ai'>('design')
const fileInput = ref<HTMLInputElement>()

const zoomPercent = computed(() => {
  void editor.state.sceneVersion
  return `${Math.round(editor.state.zoom * 100)}%`
})

const selectedNodes = computed(() => {
  void editor.state.sceneVersion
  return editor.getSelectedNodes()
})

const primaryNode = computed(() => selectedNodes.value[0] ?? null)

function channelToHex(value: number): string {
  return Math.max(0, Math.min(255, Math.round(value * 255)))
    .toString(16)
    .padStart(2, '0')
}

function parseHexToRgba(hex: string) {
  const clean = hex.trim().replace(/^#/, '')
  if (clean.length !== 6) return null
  const num = Number.parseInt(clean, 16)
  if (Number.isNaN(num)) return null
  return {
    r: ((num >> 16) & 255) / 255,
    g: ((num >> 8) & 255) / 255,
    b: (num & 255) / 255,
    a: 1,
  }
}

const primaryFillHex = computed(() => {
  const fill = primaryNode.value?.fills?.[0]
  if (!fill?.color) return '#6750a4'
  return `#${channelToHex(fill.color.r)}${channelToHex(fill.color.g)}${channelToHex(fill.color.b)}`
})

const primaryStrokeHex = computed(() => {
  const stroke = primaryNode.value?.strokes?.[0]
  if (!stroke?.color) return '#cbd5e1'
  return `#${channelToHex(stroke.color.r)}${channelToHex(stroke.color.g)}${channelToHex(stroke.color.b)}`
})

const canDistribute = computed(() => {
  void editor.state.sceneVersion
  return editor.canDistributeNodes(Array.from(editor.state.selectedIds))
})

function onFillHexChange(hex: string) {
  const node = primaryNode.value
  const color = parseHexToRgba(hex)
  if (!node || !color) return
  editor.updateNodeWithUndo(
    node.id,
    { fills: [{ type: 'SOLID', color, opacity: 1, visible: true }] },
    'Change fill'
  )
}

function onAddStroke() {
  const node = primaryNode.value
  if (!node) return
  editor.updateNodeWithUndo(
    node.id,
    {
      strokes: [
        {
          type: 'SOLID',
          color: { r: 0.78, g: 0.78, b: 0.82, a: 1 },
          weight: 1,
          opacity: 1,
          visible: true,
          align: 'INSIDE',
        },
      ],
    },
    'Add stroke'
  )
}

function onRemoveStroke() {
  const node = primaryNode.value
  if (!node) return
  editor.updateNodeWithUndo(node.id, { strokes: [] }, 'Remove stroke')
}

function onStrokeHexChange(hex: string) {
  const node = primaryNode.value
  const color = parseHexToRgba(hex)
  const current = node?.strokes?.[0]
  if (!node || !color || !current) return
  editor.updateNodeWithUndo(node.id, { strokes: [{ ...current, color }] }, 'Change stroke')
}

function onStrokeWeightChange(weight: number) {
  const node = primaryNode.value
  const current = node?.strokes?.[0]
  if (!node || !current) return
  editor.updateNodeWithUndo(
    node.id,
    { strokes: [{ ...current, weight: Math.max(0, weight) }] },
    'Change stroke width'
  )
}

function onTextAlignChange(align: 'LEFT' | 'CENTER' | 'RIGHT') {
  const node = primaryNode.value
  if (!node || node.type !== 'TEXT') return
  editor.updateNodeWithUndo(node.id, { textAlignHorizontal: align }, 'Change text align')
}

function onDistribute(axis: 'horizontal' | 'vertical') {
  editor.distributeNodes(Array.from(editor.state.selectedIds), axis)
}

function onPageColorChange(hex: string) {
  const color = parseHexToRgba(hex)
  if (!color) return
  editor.setPageColor(color)
}

function onFileChange(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (file) emit('importFig', file)
}

function deleteSelected() {
  editor.deleteSelected()
}

function numericValue(value: number | symbol, fallback = 0): number {
  return typeof value === 'number' && Number.isFinite(value) ? Math.round(value) : fallback
}
</script>

<template>
  <aside class="flex w-64 shrink-0 flex-col border-s border-border bg-card select-none">
    <!-- 顶部 Tab 切换（Design / SVG / AI）+ 实时缩放比 -->
    <div class="flex h-10 shrink-0 items-center justify-between border-b border-border/70 px-2">
      <div class="flex h-full items-center gap-1">
        <button
          type="button"
          class="relative flex h-full cursor-pointer items-center px-2.5 text-xs font-medium transition-colors"
          :class="
            activeTab === 'design'
              ? 'text-foreground after:absolute after:right-1 after:bottom-0 after:left-1 after:h-0.5 after:rounded-full after:bg-primary'
              : 'text-muted-foreground hover:text-foreground'
          "
          @click="activeTab = 'design'"
        >
          Design
        </button>
        <button
          type="button"
          class="relative flex h-full cursor-pointer items-center gap-1 px-2 text-xs font-medium transition-colors"
          :class="
            activeTab === 'code'
              ? 'text-foreground after:absolute after:right-1 after:bottom-0 after:left-1 after:h-0.5 after:rounded-full after:bg-primary'
              : 'text-muted-foreground hover:text-foreground'
          "
          @click="activeTab = 'code'"
        >
          <Code2 class="size-3.5" />
          SVG
        </button>
        <button
          type="button"
          class="relative flex h-full cursor-pointer items-center gap-1 px-2 text-xs font-medium transition-colors"
          :class="
            activeTab === 'ai'
              ? 'text-foreground after:absolute after:right-1 after:bottom-0 after:left-1 after:h-0.5 after:rounded-full after:bg-primary'
              : 'text-muted-foreground hover:text-foreground'
          "
          @click="activeTab = 'ai'"
        >
          <Sparkles class="size-3.5 text-primary" />
          AI
        </button>
      </div>

      <button
        type="button"
        class="cursor-pointer rounded-md px-1.5 py-0.5 font-mono text-[11px] text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
        title="Click to zoom to fit"
        @click="editor.zoomToFit()"
      >
        {{ zoomPercent }}
      </button>
    </div>

    <!-- Design Tab -->
    <div v-if="activeTab === 'design'" class="min-h-0 flex-1 overflow-y-auto">
      <template v-if="primaryNode">
        <!-- 图层名 + 锁定 + 删除 -->
        <StudioSection title="Layer">
          <template #actions>
            <button
              type="button"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
              :title="primaryNode.locked ? 'Unlock (Ctrl+Shift+L)' : 'Lock (Ctrl+Shift+L)'"
              @click="editor.toggleLock()"
            >
              <Lock v-if="primaryNode.locked" class="size-3.5 text-primary" />
              <Unlock v-else class="size-3.5" />
            </button>
            <button
              type="button"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-destructive/10 hover:text-destructive"
              title="Delete selected"
              @click="deleteSelected"
            >
              <Trash2 class="size-3.5" />
            </button>
          </template>
          <input
            :value="primaryNode.name"
            class="h-7 w-full rounded-md border border-transparent bg-muted/60 px-2 text-xs text-foreground outline-none transition-colors hover:border-border/80 focus-visible:border-primary/70 focus-visible:bg-background"
            @change="editor.renameNode(primaryNode.id, ($event.target as HTMLInputElement).value)"
          />
        </StudioSection>

        <!-- Position（官方 PositionControlsRoot） -->
        <PositionControlsRoot v-slot="{ xValue, yValue, wValue, hValue, rotationValue, actions }">
          <StudioSection title="Position">
            <div class="mb-2 flex items-center justify-between rounded-md bg-muted/40 p-0.5">
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Align Left" @click="actions.align('horizontal', 'min')">
                <AlignStartVertical class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Align Center H" @click="actions.align('horizontal', 'center')">
                <AlignCenterVertical class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Align Right" @click="actions.align('horizontal', 'max')">
                <AlignEndVertical class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Align Top" @click="actions.align('vertical', 'min')">
                <AlignStartHorizontal class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Align Middle V" @click="actions.align('vertical', 'center')">
                <AlignCenterHorizontal class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Align Bottom" @click="actions.align('vertical', 'max')">
                <AlignEndHorizontal class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Flip H" @click="actions.flip('horizontal')">
                <FlipHorizontal2 class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-background hover:text-foreground" title="Flip V" @click="actions.flip('vertical')">
                <FlipVertical2 class="size-3.5" />
              </button>
            </div>

            <div v-if="canDistribute" class="mb-2 grid grid-cols-2 gap-1">
              <button
                type="button"
                class="flex h-6 cursor-pointer items-center justify-center gap-1 rounded-md bg-muted/40 text-[10.5px] text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
                title="Distribute Horizontal Spacing"
                @click="onDistribute('horizontal')"
              >
                <AlignHorizontalSpaceAround class="size-3" />
                Dist H
              </button>
              <button
                type="button"
                class="flex h-6 cursor-pointer items-center justify-center gap-1 rounded-md bg-muted/40 text-[10.5px] text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
                title="Distribute Vertical Spacing"
                @click="onDistribute('vertical')"
              >
                <AlignVerticalSpaceAround class="size-3" />
                Dist V
              </button>
            </div>

            <div class="grid grid-cols-2 gap-1.5">
              <StudioInput label="X" :model-value="numericValue(xValue)" @update:model-value="(v) => actions.updateProp('x', v)" />
              <StudioInput label="Y" :model-value="numericValue(yValue)" @update:model-value="(v) => actions.updateProp('y', v)" />
              <StudioInput label="W" :model-value="numericValue(wValue, 1)" :min="1" @update:model-value="(v) => actions.updateProp('width', v)" />
              <StudioInput label="H" :model-value="numericValue(hValue, 1)" :min="1" @update:model-value="(v) => actions.updateProp('height', v)" />
              <StudioInput label="∠" suffix="°" class="col-span-2" :model-value="numericValue(rotationValue)" @update:model-value="(v) => actions.rotate(v)" />
            </div>
          </StudioSection>
        </PositionControlsRoot>

        <!-- Auto Layout（官方 LayoutControlsRoot） -->
        <LayoutControlsRoot v-slot="{ node: layoutNode, isFlex, actions }">
          <StudioSection v-if="layoutNode" title="Auto Layout">
            <template #actions>
              <button
                type="button"
                class="flex size-6 cursor-pointer items-center justify-center rounded-md transition-colors"
                :class="layoutNode.layoutMode === 'HORIZONTAL' ? 'bg-primary text-primary-foreground' : 'text-muted-foreground hover:bg-accent'"
                title="Horizontal"
                @click="editor.setLayoutMode(layoutNode.id, layoutNode.layoutMode === 'HORIZONTAL' ? 'NONE' : 'HORIZONTAL')"
              >
                <ArrowRight class="size-3.5" />
              </button>
              <button
                type="button"
                class="flex size-6 cursor-pointer items-center justify-center rounded-md transition-colors"
                :class="layoutNode.layoutMode === 'VERTICAL' ? 'bg-primary text-primary-foreground' : 'text-muted-foreground hover:bg-accent'"
                title="Vertical"
                @click="editor.setLayoutMode(layoutNode.id, layoutNode.layoutMode === 'VERTICAL' ? 'NONE' : 'VERTICAL')"
              >
                <ArrowDown class="size-3.5" />
              </button>
            </template>

            <div v-if="isFlex" class="grid grid-cols-2 gap-1.5">
              <StudioInput
                label="Gap"
                :model-value="layoutNode.itemSpacing"
                :min="0"
                @update:model-value="(v) => actions.updateProp('itemSpacing', v)"
              />
              <StudioInput
                label="Pad"
                :model-value="layoutNode.paddingTop"
                :min="0"
                @update:model-value="
                  (v) =>
                    editor.updateNodeWithUndo(
                      layoutNode.id,
                      { paddingTop: v, paddingRight: v, paddingBottom: v, paddingLeft: v },
                      'Update padding'
                    )
                "
              />
            </div>
            <p v-else class="text-[11px] text-muted-foreground/75">
              点击右上角方向图标启用 Auto Layout (Shift+A)
            </p>
          </StudioSection>
        </LayoutControlsRoot>

        <!-- Appearance（官方 AppearanceControlsRoot） -->
        <AppearanceControlsRoot v-slot="{ opacityPercent, cornerRadiusValue, hasCornerRadius, visibilityState, actions }">
          <StudioSection title="Appearance">
            <template #actions>
              <button
                type="button"
                class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground hover:bg-accent hover:text-foreground"
                @click="actions.toggleVisibility()"
              >
                <Eye v-if="visibilityState !== 'hidden'" class="size-3.5" />
                <EyeOff v-else class="size-3.5 opacity-60" />
              </button>
            </template>

            <div class="grid grid-cols-2 gap-1.5">
              <StudioInput
                label="Op"
                suffix="%"
                :model-value="numericValue(opacityPercent, 100)"
                :min="0"
                :max="100"
                @update:model-value="(v) => actions.updateProp('opacity', v)"
              />
              <StudioInput
                v-if="hasCornerRadius"
                label="R"
                :model-value="numericValue(cornerRadiusValue, 0)"
                :min="0"
                @update:model-value="(v) => actions.updateUniformRadius(v)"
              />
            </div>
          </StudioSection>
        </AppearanceControlsRoot>

        <!-- Fill（官方 FillRoot + FillSwatch） -->
        <StudioSection v-if="primaryNode.fills[0]" title="Fill">
          <FillRoot
            v-slot="{ fill }"
            :fill="primaryNode.fills[0]"
            @update="(next) => editor.updateNodeWithUndo(primaryNode.id, { fills: [next] }, 'Update fill')"
          >
            <div class="flex h-7 items-center gap-2 rounded-md bg-muted/60 px-2">
              <FillSwatch :fill="fill" class="relative size-4 shrink-0 overflow-hidden rounded border border-border/80">
                <input
                  type="color"
                  :value="primaryFillHex"
                  class="absolute inset-0 h-full w-full cursor-pointer opacity-0"
                  @input="onFillHexChange(($event.target as HTMLInputElement).value)"
                />
              </FillSwatch>
              <input
                :value="primaryFillHex.toUpperCase()"
                class="min-w-0 flex-1 bg-transparent font-mono text-[11.5px] text-foreground outline-none"
                @change="onFillHexChange(($event.target as HTMLInputElement).value)"
              />
              <span class="font-mono text-[11px] text-muted-foreground">100%</span>
            </div>
          </FillRoot>
        </StudioSection>

        <!-- Stroke -->
        <StudioSection title="Stroke">
          <template #actions>
            <button
              v-if="primaryNode.strokes[0]"
              type="button"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
              title="Remove stroke"
              @click="onRemoveStroke"
            >
              <Minus class="size-3.5" />
            </button>
            <button
              v-else
              type="button"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
              title="Add stroke"
              @click="onAddStroke"
            >
              <Plus class="size-3.5" />
            </button>
          </template>
          <div v-if="primaryNode.strokes[0]" class="space-y-1.5">
            <div class="flex h-7 items-center gap-2 rounded-md bg-muted/60 px-2">
              <label
                class="relative size-4 shrink-0 cursor-pointer overflow-hidden rounded border border-border/80"
                :style="{ backgroundColor: primaryStrokeHex }"
              >
                <input
                  type="color"
                  :value="primaryStrokeHex"
                  class="absolute inset-0 h-full w-full cursor-pointer opacity-0"
                  @input="onStrokeHexChange(($event.target as HTMLInputElement).value)"
                />
              </label>
              <input
                :value="primaryStrokeHex.toUpperCase()"
                class="min-w-0 flex-1 bg-transparent font-mono text-[11.5px] text-foreground outline-none"
                @change="onStrokeHexChange(($event.target as HTMLInputElement).value)"
              />
              <StudioInput
                label="W"
                class="w-16"
                :model-value="Math.round(primaryNode.strokes[0].weight ?? 1)"
                :min="0"
                @update:model-value="onStrokeWeightChange"
              />
            </div>
          </div>
          <p v-else class="text-[11px] text-muted-foreground/75">点击 + 添加描边</p>
        </StudioSection>

        <!-- Typography（仅文本图层显示） -->
        <StudioSection v-if="primaryNode.type === 'TEXT'" title="Typography">
          <div class="space-y-1.5">
            <textarea
              :value="primaryNode.text"
              rows="2"
              class="w-full resize-none rounded-md border border-transparent bg-muted/60 px-2 py-1 text-xs text-foreground outline-none transition-colors hover:border-border/80 focus-visible:border-primary/70 focus-visible:bg-background"
              @change="
                editor.updateNodeWithUndo(
                  primaryNode.id,
                  { text: ($event.target as HTMLTextAreaElement).value },
                  'Edit text'
                )
              "
            />
            <div class="grid grid-cols-2 gap-1.5">
              <StudioInput
                label="Size"
                :model-value="Math.round(primaryNode.fontSize || 14)"
                :min="8"
                @update:model-value="(v) => editor.updateNodeWithUndo(primaryNode.id, { fontSize: v }, 'Change font size')"
              />
              <div class="flex items-center justify-between rounded-md bg-muted/60 p-0.5">
                <button
                  type="button"
                  class="flex h-6 flex-1 cursor-pointer items-center justify-center rounded transition-colors"
                  :class="primaryNode.textAlignHorizontal === 'LEFT' ? 'bg-background text-foreground shadow-xs' : 'text-muted-foreground hover:text-foreground'"
                  title="Align Left"
                  @click="onTextAlignChange('LEFT')"
                >
                  <AlignLeft class="size-3" />
                </button>
                <button
                  type="button"
                  class="flex h-6 flex-1 cursor-pointer items-center justify-center rounded transition-colors"
                  :class="primaryNode.textAlignHorizontal === 'CENTER' ? 'bg-background text-foreground shadow-xs' : 'text-muted-foreground hover:text-foreground'"
                  title="Align Center"
                  @click="onTextAlignChange('CENTER')"
                >
                  <AlignCenter class="size-3" />
                </button>
                <button
                  type="button"
                  class="flex h-6 flex-1 cursor-pointer items-center justify-center rounded transition-colors"
                  :class="primaryNode.textAlignHorizontal === 'RIGHT' ? 'bg-background text-foreground shadow-xs' : 'text-muted-foreground hover:text-foreground'"
                  title="Align Right"
                  @click="onTextAlignChange('RIGHT')"
                >
                  <AlignRight class="size-3" />
                </button>
              </div>
            </div>
          </div>
        </StudioSection>
      </template>

      <!-- 未选中图层时：显示与官方一致的 Page / Document 面板 -->
      <template v-else>
        <StudioSection title="Page">
          <div class="flex h-7 items-center gap-2 rounded-md bg-muted/60 px-2">
            <label class="relative size-4 shrink-0 cursor-pointer overflow-hidden rounded border border-border/80 bg-background">
              <input
                type="color"
                value="#f5f5f5"
                class="absolute inset-0 h-full w-full cursor-pointer opacity-0"
                @input="onPageColorChange(($event.target as HTMLInputElement).value)"
              />
            </label>
            <span class="flex-1 font-mono text-[11.5px] text-foreground">Canvas Background</span>
            <span class="font-mono text-[11px] text-muted-foreground">100%</span>
          </div>
        </StudioSection>

        <StudioSection title="Document">
          <input ref="fileInput" type="file" accept=".fig" class="hidden" @change="onFileChange" />
          <Button variant="outline" size="sm" class="w-full justify-center text-xs" @click="fileInput?.click()">
            <Upload class="size-3.5" />
            Import .fig file
          </Button>
        </StudioSection>
      </template>

      <!-- Export 区域（始终可用） -->
      <StudioSection title="Export">
        <div class="grid grid-cols-3 gap-1.5">
          <Button variant="outline" size="sm" class="h-7 px-2 text-[11px]" @click="emit('exportSvg')">
            <Download class="size-3" />
            SVG
          </Button>
          <Button variant="outline" size="sm" class="h-7 px-2 text-[11px]" @click="emit('exportPng')">
            <ImageIcon class="size-3" />
            PNG
          </Button>
          <Button variant="outline" size="sm" class="h-7 px-2 text-[11px]" @click="emit('exportFig')">
            <Download class="size-3" />
            FIG
          </Button>
        </div>
      </StudioSection>
    </div>

    <!-- SVG Code 预览 Tab -->
    <div v-else-if="activeTab === 'code'" class="flex min-h-0 flex-1 flex-col p-3">
      <div class="mb-2 flex items-center justify-between">
        <span class="text-[11px] font-semibold text-muted-foreground">SVG Markup</span>
        <Button variant="outline" size="sm" class="h-6 px-2 text-[11px]" @click="emit('copySvg')">
          <Copy class="size-3" />
          Copy
        </Button>
      </div>
      <pre
        class="min-h-0 flex-1 overflow-auto rounded-lg border border-border bg-muted/40 p-2.5 font-mono text-[11px] leading-relaxed text-foreground/85 select-text"
      >{{ props.svgPreview || '<!-- Select or draw layers to inspect SVG -->' }}</pre>
    </div>

    <!-- AI Agent 对话 Tab -->
    <div v-else class="flex min-h-0 flex-1 flex-col overflow-hidden">
      <slot name="ai" />
    </div>
  </aside>
</template>
