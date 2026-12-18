<script setup lang="ts">
import { computed, ref } from 'vue'
import { VirtualList } from '@agent/design-system'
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
  Package,
  Plus,
  Sparkles,
  Trash2,
  Unlock,
  Upload,
  WrapText,
} from 'lucide-vue-next'
import {
  formatSvgByteSize,
  tokenizeSvgLines,
  type SvgTokenKind,
} from '../utils/svgHighlight'
import StudioInput from './StudioInput.vue'
import StudioSection from './StudioSection.vue'

type ExportFormat = 'svg' | 'png' | 'fig'

export type StudioInspectorTab = 'design' | 'code' | 'ai'

const props = defineProps<{
  svgPreview?: string
  documentName?: string
  activeTab?: StudioInspectorTab
  aiRunning?: boolean
}>()

const emit = defineEmits<{
  'update:activeTab': [tab: StudioInspectorTab]
  importFile: [file: File]
  importFig: [file: File]
  exportFig: []
  exportSvg: []
  exportPng: []
  copySvg: []
}>()

const editor = useEditor()
const innerTab = ref<StudioInspectorTab>('design')
const activeTab = computed<StudioInspectorTab>({
  get: () => props.activeTab ?? innerTab.value,
  set: (next) => {
    innerTab.value = next
    emit('update:activeTab', next)
  },
})
const selectedExportFormat = ref<ExportFormat>('svg')
const wordWrap = ref(false)
const isDropHover = ref(false)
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

const exportTargetLabel = computed(() => {
  if (selectedNodes.value.length > 1) {
    return `${primaryNode.value?.name ?? 'Layers'} +${selectedNodes.value.length - 1}`
  }
  return primaryNode.value?.name ?? props.documentName ?? 'Canvas'
})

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

const pageColorHex = computed(() => {
  void editor.state.sceneVersion
  const color = editor.state.pageColor
  if (!color) return '#ffffff'
  return `#${channelToHex(color.r)}${channelToHex(color.g)}${channelToHex(color.b)}`
})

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

const svgByteSize = computed(() =>
  activeTab.value === 'code' ? formatSvgByteSize(props.svgPreview ?? '') : '0 B'
)
const highlightedSvgLines = computed(() =>
  activeTab.value === 'code' ? tokenizeSvgLines(props.svgPreview ?? '') : []
)
const keyOfSvgLine = (line: { lineNumber: number }) => String(line.lineNumber)

function tokenClass(kind: SvgTokenKind): string {
  switch (kind) {
    case 'tag':
      return 'text-primary'
    case 'attr':
      return 'text-[#66587A] dark:text-[#D1BFE7]'
    case 'value':
      return 'text-[#705D05] dark:text-[#E9C46A]'
    case 'comment':
      return 'italic text-muted-foreground'
    case 'punct':
      return 'text-muted-foreground'
    default:
      return 'text-foreground'
  }
}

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

function resetPageColor() {
  editor.setPageColor({ r: 1, g: 1, b: 1, a: 1 })
}

function dispatchImportedFile(file: File) {
  emit('importFile', file)
  if (/\.fig$/i.test(file.name)) {
    emit('importFig', file)
  }
}

function onFileChange(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (file) dispatchImportedFile(file)
}

function onFileDrop(event: DragEvent) {
  isDropHover.value = false
  const file = event.dataTransfer?.files?.[0]
  if (file) dispatchImportedFile(file)
}

function triggerExport(format: ExportFormat = selectedExportFormat.value) {
  selectedExportFormat.value = format
  if (format === 'svg') emit('exportSvg')
  else if (format === 'png') emit('exportPng')
  else emit('exportFig')
}

function deleteSelected() {
  editor.deleteSelected()
}

function numericValue(value: number | symbol, fallback = 0): number {
  return typeof value === 'number' && Number.isFinite(value) ? Math.round(value) : fallback
}
</script>

<template>
  <aside class="flex h-full w-full min-w-0 flex-col bg-card select-none">
    <!-- 顶部分段式 Tab 栏（Design / </> SVG / AI） -->
    <div class="flex h-11 shrink-0 items-center justify-between gap-2 border-b border-border bg-muted/35 px-3">
      <div class="flex items-center gap-0.5 rounded-md bg-muted/75 p-0.5">
        <button
          type="button"
          class="flex h-7 cursor-pointer items-center rounded-sm px-2.5 text-xs font-medium transition-colors"
          :class="
            activeTab === 'design'
              ? 'border border-border/70 bg-card text-primary shadow-2xs'
              : 'text-muted-foreground hover:text-foreground'
          "
          @click="activeTab = 'design'"
        >
          Design
        </button>
        <button
          type="button"
          class="flex h-7 cursor-pointer items-center gap-1 rounded-sm px-2 text-xs font-medium transition-colors"
          :class="
            activeTab === 'code'
              ? 'border border-border/70 bg-card text-primary shadow-2xs'
              : 'text-muted-foreground hover:text-foreground'
          "
          @click="activeTab = 'code'"
        >
          <span class="font-mono text-[11px]">&lt;/&gt;</span>
          <span>SVG</span>
        </button>
        <button
          type="button"
          class="relative flex h-7 cursor-pointer items-center gap-1 rounded-sm px-2 text-xs font-medium transition-colors"
          :class="
            activeTab === 'ai'
              ? 'border border-border/70 bg-card text-primary shadow-2xs'
              : 'text-muted-foreground hover:text-foreground'
          "
          @click="activeTab = 'ai'"
        >
          <Sparkles class="size-3.5" />
          <span>AI</span>
          <span
            v-if="aiRunning && activeTab !== 'ai'"
            class="size-1.5 rounded-full bg-primary animate-pulse"
            title="Design Agent 正在后台运行"
          />
        </button>
      </div>

      <div v-if="activeTab === 'ai'" class="flex shrink-0 items-center gap-1 text-muted-foreground">
        <slot name="ai-actions" />
      </div>
      <button
        v-else
        type="button"
        class="shrink-0 cursor-pointer rounded-full border border-border bg-card px-2 py-0.5 font-mono text-[11px] text-muted-foreground transition-colors hover:border-primary/40 hover:text-foreground"
        title="点击适应画布缩放"
        @click="editor.zoomToFit()"
      >
        {{ zoomPercent }}
      </button>
    </div>

    <!-- ============================================================
         面板 1：Design 属性检查器
         ============================================================ -->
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
            class="h-8 w-full rounded-md border border-border bg-muted/35 px-2.5 text-xs text-foreground outline-none transition-colors hover:border-primary/40 focus-visible:border-primary focus-visible:bg-card"
            @change="editor.renameNode(primaryNode.id, ($event.target as HTMLInputElement).value)"
          />
        </StudioSection>

        <!-- Position -->
        <PositionControlsRoot v-slot="{ xValue, yValue, wValue, hValue, rotationValue, actions }">
          <StudioSection title="Position">
            <div class="mb-2 flex items-center justify-between rounded-md border border-border/60 bg-muted/35 p-0.5">
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Align Left" @click="actions.align('horizontal', 'min')">
                <AlignStartVertical class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Align Center H" @click="actions.align('horizontal', 'center')">
                <AlignCenterVertical class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Align Right" @click="actions.align('horizontal', 'max')">
                <AlignEndVertical class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Align Top" @click="actions.align('vertical', 'min')">
                <AlignStartHorizontal class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Align Middle V" @click="actions.align('vertical', 'center')">
                <AlignCenterHorizontal class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Align Bottom" @click="actions.align('vertical', 'max')">
                <AlignEndHorizontal class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Flip H" @click="actions.flip('horizontal')">
                <FlipHorizontal2 class="size-3.5" />
              </button>
              <button type="button" class="flex size-6 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-card hover:text-foreground" title="Flip V" @click="actions.flip('vertical')">
                <FlipVertical2 class="size-3.5" />
              </button>
            </div>

            <div v-if="canDistribute" class="mb-2 grid grid-cols-2 gap-1">
              <button
                type="button"
                class="flex h-6 cursor-pointer items-center justify-center gap-1 rounded-md border border-border/60 bg-muted/35 text-[10.5px] text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
                title="Distribute Horizontal Spacing"
                @click="onDistribute('horizontal')"
              >
                <AlignHorizontalSpaceAround class="size-3" />
                Dist H
              </button>
              <button
                type="button"
                class="flex h-6 cursor-pointer items-center justify-center gap-1 rounded-md border border-border/60 bg-muted/35 text-[10.5px] text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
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

        <!-- Auto Layout -->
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

        <!-- Appearance -->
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

        <!-- Fill -->
        <StudioSection v-if="primaryNode.fills[0]" title="Fill">
          <FillRoot
            v-slot="{ fill }"
            :fill="primaryNode.fills[0]"
            @update="(next) => editor.updateNodeWithUndo(primaryNode.id, { fills: [next] }, 'Update fill')"
          >
            <div class="flex h-9 items-center justify-between rounded-md border border-border bg-muted/35 px-2.5">
              <div class="flex min-w-0 flex-1 items-center gap-2">
                <FillSwatch :fill="fill" class="relative size-5 shrink-0 overflow-hidden rounded-sm border border-border">
                  <input
                    type="color"
                    :value="primaryFillHex"
                    class="absolute inset-0 h-full w-full cursor-pointer opacity-0"
                    @input="onFillHexChange(($event.target as HTMLInputElement).value)"
                  />
                </FillSwatch>
                <input
                  :value="primaryFillHex.toUpperCase()"
                  class="min-w-0 flex-1 bg-transparent font-mono text-xs text-foreground outline-none"
                  @change="onFillHexChange(($event.target as HTMLInputElement).value)"
                />
              </div>
              <div class="flex items-center gap-1 font-mono text-[11px] text-muted-foreground">
                <span class="mx-1 h-4 w-px bg-border" />
                <span>100%</span>
              </div>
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
            <div class="flex h-9 items-center gap-2 rounded-md border border-border bg-muted/35 px-2.5">
              <label
                class="relative size-5 shrink-0 cursor-pointer overflow-hidden rounded-sm border border-border"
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
                class="min-w-0 flex-1 bg-transparent font-mono text-xs text-foreground outline-none"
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

        <!-- Typography -->
        <StudioSection v-if="primaryNode.type === 'TEXT'" title="Typography">
          <div class="space-y-1.5">
            <textarea
              :value="primaryNode.text"
              rows="2"
              class="w-full resize-none rounded-md border border-border bg-muted/35 px-2.5 py-1.5 text-xs text-foreground outline-none transition-colors hover:border-primary/40 focus-visible:border-primary focus-visible:bg-card"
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
              <div class="flex items-center justify-between rounded-md border border-border/60 bg-muted/35 p-0.5">
                <button
                  type="button"
                  class="flex h-6 flex-1 cursor-pointer items-center justify-center rounded transition-colors"
                  :class="primaryNode.textAlignHorizontal === 'LEFT' ? 'bg-card text-foreground shadow-2xs' : 'text-muted-foreground hover:text-foreground'"
                  title="Align Left"
                  @click="onTextAlignChange('LEFT')"
                >
                  <AlignLeft class="size-3" />
                </button>
                <button
                  type="button"
                  class="flex h-6 flex-1 cursor-pointer items-center justify-center rounded transition-colors"
                  :class="primaryNode.textAlignHorizontal === 'CENTER' ? 'bg-card text-foreground shadow-2xs' : 'text-muted-foreground hover:text-foreground'"
                  title="Align Center"
                  @click="onTextAlignChange('CENTER')"
                >
                  <AlignCenter class="size-3" />
                </button>
                <button
                  type="button"
                  class="flex h-6 flex-1 cursor-pointer items-center justify-center rounded transition-colors"
                  :class="primaryNode.textAlignHorizontal === 'RIGHT' ? 'bg-card text-foreground shadow-2xs' : 'text-muted-foreground hover:text-foreground'"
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

      <!-- 未选中图层时：Page + Document 导入拖拽区 -->
      <div v-else class="flex flex-col gap-5 px-4 pt-4 pb-2">
        <!-- Page -->
        <div class="flex flex-col gap-2">
          <div class="flex items-center justify-between">
            <span class="text-sm font-semibold text-foreground">Page</span>
            <button
              type="button"
              aria-label="重置背景"
              title="重置画布背景为纯白"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
              @click="resetPageColor"
            >
              <Eye class="size-4" />
            </button>
          </div>
          <div class="flex h-9 items-center justify-between rounded-md border border-border bg-muted/35 px-2.5">
            <div class="flex min-w-0 flex-1 items-center gap-2">
              <label
                class="relative size-5 shrink-0 cursor-pointer overflow-hidden rounded-sm border border-border"
                :style="{ backgroundColor: pageColorHex }"
              >
                <input
                  type="color"
                  :value="pageColorHex"
                  class="absolute inset-0 h-full w-full cursor-pointer opacity-0"
                  @input="onPageColorChange(($event.target as HTMLInputElement).value)"
                />
              </label>
              <input
                :value="pageColorHex.toUpperCase()"
                class="min-w-0 flex-1 bg-transparent font-mono text-xs text-foreground outline-none"
                @change="onPageColorChange(($event.target as HTMLInputElement).value)"
              />
            </div>
            <div class="flex items-center gap-1 font-mono text-[11px] text-muted-foreground">
              <span class="mx-1 h-4 w-px bg-border" />
              <span>100%</span>
            </div>
          </div>
        </div>

        <!-- Document 导入拖拽区 -->
        <div class="flex flex-col gap-2 border-t border-border/70 pt-3.5">
          <span class="text-sm font-semibold text-foreground">Document</span>
          <input
            ref="fileInput"
            type="file"
            accept=".fig,.svg,image/svg+xml"
            class="hidden"
            @change="onFileChange"
          />
          <button
            type="button"
            class="flex cursor-pointer flex-col items-center justify-center gap-1 rounded-xl border border-dashed p-4 text-center transition-colors"
            :class="
              isDropHover
                ? 'border-primary bg-accent/55'
                : 'border-border bg-muted/35 hover:border-primary hover:bg-muted/65'
            "
            @click="fileInput?.click()"
            @dragover.prevent="isDropHover = true"
            @dragleave="isDropHover = false"
            @drop.prevent="onFileDrop"
          >
            <div class="mb-0.5 flex size-9 items-center justify-center rounded-full bg-accent text-primary">
              <Upload class="size-4" />
            </div>
            <span class="text-xs font-medium text-foreground">Import .fig file</span>
            <span class="text-xs text-muted-foreground">支持拖拽 .fig / .svg 文件导入</span>
          </button>
        </div>
      </div>

      <!-- Export 格式卡片（选中/未选中时始终可用） -->
      <div class="flex flex-col gap-2.5 border-t border-border/70 px-4 py-3.5">
        <div class="flex items-center justify-between gap-2">
          <span class="text-sm font-semibold text-foreground">Export</span>
          <span
            class="max-w-[140px] truncate text-[11px] font-medium text-muted-foreground"
            :title="exportTargetLabel"
          >
            {{ exportTargetLabel }}
          </span>
        </div>

        <div class="grid grid-cols-3 gap-2">
          <button
            type="button"
            class="flex cursor-pointer flex-col items-center gap-1 rounded-md border p-2 transition-colors"
            :class="
              selectedExportFormat === 'svg'
                ? 'border-primary bg-accent/35 ring-1 ring-primary/25'
                : 'border-border bg-card hover:border-primary/60 hover:bg-muted/35'
            "
            title="选择 SVG 矢量格式（双击立即导出）"
            @click="selectedExportFormat = 'svg'"
            @dblclick="triggerExport('svg')"
          >
            <Code2 class="size-4 text-primary" />
            <span class="text-xs font-medium text-foreground">SVG</span>
            <span class="font-mono text-[10px] text-muted-foreground">Vector</span>
          </button>

          <button
            type="button"
            class="flex cursor-pointer flex-col items-center gap-1 rounded-md border p-2 transition-colors"
            :class="
              selectedExportFormat === 'png'
                ? 'border-primary bg-accent/35 ring-1 ring-primary/25'
                : 'border-border bg-card hover:border-primary/60 hover:bg-muted/35'
            "
            title="选择 PNG 2x 位图格式（双击立即导出）"
            @click="selectedExportFormat = 'png'"
            @dblclick="triggerExport('png')"
          >
            <ImageIcon class="size-4 text-primary" />
            <span class="text-xs font-medium text-foreground">PNG</span>
            <span class="font-mono text-[10px] text-muted-foreground">2x @DPI</span>
          </button>

          <button
            type="button"
            class="flex cursor-pointer flex-col items-center gap-1 rounded-md border p-2 transition-colors"
            :class="
              selectedExportFormat === 'fig'
                ? 'border-primary bg-accent/35 ring-1 ring-primary/25'
                : 'border-border bg-card hover:border-primary/60 hover:bg-muted/35'
            "
            title="选择 FIG 源文件格式（双击立即导出）"
            @click="selectedExportFormat = 'fig'"
            @dblclick="triggerExport('fig')"
          >
            <Package class="size-4 text-primary" />
            <span class="text-xs font-medium text-foreground">FIG</span>
            <span class="font-mono text-[10px] text-muted-foreground">Source</span>
          </button>
        </div>

        <button
          type="button"
          class="mt-0.5 flex h-9 w-full cursor-pointer items-center justify-center gap-1.5 rounded-md bg-primary text-xs font-medium text-primary-foreground transition-colors hover:bg-primary/90"
          @click="triggerExport()"
        >
          <Download class="size-4" />
          <span>导出当前画板</span>
        </button>
      </div>
    </div>

    <!-- ============================================================
         面板 2：</> SVG 代码预览面板
         ============================================================ -->
    <div v-else-if="activeTab === 'code'" class="flex min-h-0 flex-1 flex-col overflow-hidden">
      <!-- 代码工具头 -->
      <div class="flex h-10 shrink-0 items-center justify-between gap-2 border-b border-border/70 px-3">
        <div class="flex min-w-0 items-center gap-1.5">
          <span class="truncate text-xs font-semibold text-foreground">SVG Markup</span>
          <span class="shrink-0 rounded-sm bg-accent px-1.5 py-0.5 font-mono text-[10px] text-accent-foreground">
            {{ svgByteSize }}
          </span>
        </div>

        <div class="flex shrink-0 items-center gap-1">
          <button
            type="button"
            title="自动换行"
            class="flex h-7 cursor-pointer items-center gap-1 rounded-md px-2 text-[11px] font-medium transition-colors"
            :class="
              wordWrap
                ? 'bg-accent text-primary'
                : 'text-muted-foreground hover:bg-muted/70 hover:text-foreground'
            "
            @click="wordWrap = !wordWrap"
          >
            <WrapText class="size-3.5" />
            <span>换行</span>
          </button>

          <button
            type="button"
            class="flex h-7 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[11px] font-medium text-foreground transition-colors hover:bg-muted/45"
            @click="emit('copySvg')"
          >
            <Copy class="size-3.5 text-primary" />
            <span>复制</span>
          </button>
        </div>
      </div>

      <!-- 语法高亮代码区（虚拟滚动：几千行矢量路径也只挂载视口内行，杜绝数万 span 撑爆内存） -->
      <div class="flex min-h-0 flex-1 flex-col overflow-hidden bg-muted/35 p-3">
        <VirtualList
          :items="highlightedSvgLines"
          :item-key="keyOfSvgLine"
          :estimate-size="24"
          :overscan="12"
          class="min-h-0 flex-1 overflow-auto rounded-xl border border-border bg-card p-3 font-mono text-[11.5px] leading-6 select-text"
        >
          <template #default="{ item: line }">
            <div class="grid grid-cols-[28px_minmax(0,1fr)] gap-x-2.5">
              <span class="text-right text-muted-foreground/70 select-none">
                {{ line.lineNumber }}
              </span>
              <span :class="wordWrap ? 'break-all whitespace-pre-wrap' : 'whitespace-pre'">
                <span
                  v-for="(token, tokenIdx) in line.tokens"
                  :key="tokenIdx"
                  :class="tokenClass(token.kind)"
                >{{ token.text }}</span>
              </span>
            </div>
          </template>
        </VirtualList>
      </div>
    </div>

    <!-- ============================================================
         面板 3：AI Design Agent 面板（保持挂载，切 Tab 不丢失流式生成与草稿）
         ============================================================ -->
    <div v-show="activeTab === 'ai'" class="flex min-h-0 flex-1 flex-col overflow-hidden">
      <slot name="ai" />
    </div>
  </aside>
</template>
