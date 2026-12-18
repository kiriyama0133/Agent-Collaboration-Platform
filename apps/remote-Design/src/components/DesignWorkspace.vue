<script setup lang="ts">
import { computed, onActivated, onBeforeUnmount, onDeactivated, onMounted, ref } from 'vue'
import { Dropdown, SplitPane, toaster, type SplitterPanel } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import {
  StudioActionBar,
  StudioContextMenu,
  StudioFloatingToolbar,
  StudioInspectorPanel,
  StudioLayersPanel,
  useStudioShortcuts,
} from '@agent/openpencil-ui'
import { useEditor } from '@open-pencil/vue'
import { CanvasRoot, CanvasSurface } from '@open-pencil/vue/canvas'
import { useEditorKeyboard } from '@open-pencil/vue/editor/keyboard'
import { History, Loader2, Plus } from 'lucide-vue-next'
import { syncInstalledPluginsToRegistry } from '@agent/tools'
import { useDesignAiStore } from '../stores/designAiStore'
import { useDesignStore } from '../stores/designStore'
import DesignAiChat from './DesignAiChat.vue'

/** SplitPane 面板必须使用模块级常量数组，避免重渲染时重置拖拽宽度 */
const WORKSPACE_PANELS: SplitterPanel[] = [
  { id: 'canvas', minSize: 42 },
  { id: 'inspector', minSize: 20, maxSize: 52 },
]
const DEFAULT_PANEL_SIZES = [74, 26]

const { t } = useI18n()
const store = useDesignStore()
const aiStore = useDesignAiStore()
const editor = useEditor()
const isWorkspaceActive = ref(true)

void syncInstalledPluginsToRegistry()
useEditorKeyboard({ active: isWorkspaceActive })
useStudioShortcuts(isWorkspaceActive)

const canvasReady = ref(false)
const canvasError = ref<string | null>(null)
const inspectorTab = ref<'design' | 'code' | 'ai'>('design')
const aiChatRef = ref<InstanceType<typeof DesignAiChat> | null>(null)

// 仅在真正打开 </> SVG 标签页时才执行整幅画布 SVG 导出，避免 AI 高频绘制期间每步全量生成大型路径字符串
const svgPreview = computed(() => {
  if (inspectorTab.value !== 'code') return ''
  void editor.state.sceneVersion
  try {
    return store.exportSvgMarkup()
  } catch {
    return ''
  }
})

async function onCanvasReady() {
  canvasReady.value = true
  canvasError.value = null
  await store.ensureHydrated()
  editor.zoomToFit()
}

function onCanvasFailed(error: unknown) {
  canvasError.value = error instanceof Error ? error.message : String(error)
}

function triggerDownload(filename: string, url: string) {
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  link.click()
}

function handleExportSvg() {
  try {
    const svg = store.exportSvgMarkup()
    const blob = new Blob([svg], { type: 'image/svg+xml;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    triggerDownload(`${store.activeCanvas?.name ?? 'design'}.svg`, url)
    URL.revokeObjectURL(url)
    toaster.success({ title: t('design.toast.exportedSvg') })
  } catch (error) {
    toaster.error({
      title: t('design.toast.exportFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

async function handleCopySvg() {
  try {
    const svg = store.exportSvgMarkup()
    await navigator.clipboard.writeText(svg)
    toaster.success({ title: t('design.toast.copiedSvg') })
  } catch (error) {
    toaster.error({
      title: t('design.toast.exportFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

async function handleExportPng() {
  try {
    const dataUrl = await store.exportPngDataUrl(undefined, 2)
    triggerDownload(`${store.activeCanvas?.name ?? 'design'}.png`, dataUrl)
    toaster.success({ title: t('design.toast.exportedPng') })
  } catch (error) {
    toaster.error({
      title: t('design.toast.exportFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

async function handleExportFig() {
  try {
    const bytes = await store.exportFigBytes()
    const copy = new Uint8Array(bytes.byteLength)
    copy.set(bytes)
    const blob = new Blob([copy], { type: 'application/octet-stream' })
    const url = URL.createObjectURL(blob)
    triggerDownload(`${store.activeCanvas?.name ?? 'design'}.fig`, url)
    URL.revokeObjectURL(url)
    toaster.success({ title: '已导出 .fig 文件' })
  } catch (error) {
    toaster.error({
      title: t('design.toast.exportFailed'),
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

async function handleImportFile(file: File) {
  const lower = file.name.toLowerCase()
  try {
    if (lower.endsWith('.svg') || file.type === 'image/svg+xml') {
      const imported = await store.importSvgFromFile(file)
      toaster.success({ title: `已导入 SVG 图层「${imported.name}」` })
      return
    }
    const imported = await store.importFigFromFile(file)
    toaster.success({ title: `已导入「${imported.name}」` })
  } catch (error) {
    toaster.error({
      title: '导入文件失败',
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

onMounted(() => {
  void store.ensureHydrated()
})

onActivated(() => {
  isWorkspaceActive.value = true
  editor.requestRender()
})

onDeactivated(() => {
  isWorkspaceActive.value = false
  void store.saveActiveCanvas()
})

onBeforeUnmount(() => {
  void store.saveActiveCanvas()
})
</script>

<template>
  <div class="flex h-full min-h-0 w-full overflow-hidden bg-background text-foreground">
    <!-- 左侧：Pages + Layers 面板 -->
    <StudioLayersPanel :document-name="store.activeCanvas?.name ?? t('design.title')" />

    <!-- 中间画布 + 右侧可拖拽宽度的 Design / SVG / AI 检查器 -->
    <SplitPane
      :panels="WORKSPACE_PANELS"
      :default-size="DEFAULT_PANEL_SIZES"
      class="h-full min-h-0 min-w-0 flex-1"
    >
      <template #canvas>
        <div class="relative h-full min-h-0 w-full overflow-hidden bg-muted/30">
          <StudioContextMenu>
            <CanvasRoot
              show-rulers
              input
              class="relative h-full w-full"
              @ready="onCanvasReady"
              @failed="onCanvasFailed"
            >
              <CanvasSurface class="block h-full w-full" />
            </CanvasRoot>
          </StudioContextMenu>

          <!-- 顶部上下文快捷操作栏 -->
          <div class="pointer-events-none absolute inset-x-0 top-3 z-20 flex justify-center">
            <StudioActionBar />
          </div>

          <!-- 底部悬浮胶囊工具栏 -->
          <div class="pointer-events-none absolute inset-x-0 bottom-4 z-20 flex justify-center">
            <StudioFloatingToolbar />
          </div>

          <div
            v-if="!canvasReady && !canvasError"
            class="pointer-events-none absolute inset-0 flex flex-col items-center justify-center gap-2 bg-background/80 text-xs text-muted-foreground"
          >
            <Loader2 class="size-5 animate-spin text-primary" />
            <span>Loading OpenPencil Skia CanvasKit...</span>
          </div>

          <div
            v-if="canvasError"
            class="absolute inset-0 flex flex-col items-center justify-center gap-2 bg-background/90 p-6 text-center text-xs text-destructive"
          >
            <p class="font-medium">OpenPencil CanvasKit failed to initialize</p>
            <p class="max-w-md opacity-80">{{ canvasError }}</p>
          </div>
        </div>
      </template>

      <template #inspector>
        <StudioInspectorPanel
          v-model:active-tab="inspectorTab"
          :svg-preview="svgPreview"
          :document-name="store.activeCanvas?.name ?? t('design.title')"
          :ai-running="aiStore.isRunning"
          @import-file="handleImportFile"
          @export-fig="handleExportFig"
          @export-svg="handleExportSvg"
          @export-png="handleExportPng"
          @copy-svg="handleCopySvg"
        >
          <template #ai-actions>
            <Dropdown
              :items="aiChatRef?.historyItems ?? []"
              content-class="max-h-72 overflow-auto"
              @select="(val) => aiChatRef?.onHistorySelect(val)"
            >
              <template #trigger>
                <button
                  type="button"
                  aria-label="历史"
                  title="历史会话"
                  :disabled="aiChatRef?.isRunning"
                  class="flex size-7 cursor-pointer items-center justify-center rounded-sm text-muted-foreground transition-colors hover:bg-muted hover:text-foreground disabled:opacity-40"
                >
                  <History class="size-4" />
                </button>
              </template>
            </Dropdown>
            <button
              type="button"
              aria-label="新对话"
              title="新对话"
              :disabled="aiChatRef?.isRunning"
              class="flex size-7 cursor-pointer items-center justify-center rounded-sm text-muted-foreground transition-colors hover:bg-muted hover:text-foreground disabled:opacity-40"
              @click="aiChatRef?.startNewChat()"
            >
              <Plus class="size-4" />
            </button>
          </template>

          <template #ai>
            <DesignAiChat ref="aiChatRef" />
          </template>
        </StudioInspectorPanel>
      </template>
    </SplitPane>
  </div>
</template>
