<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { toaster } from '@agent/design-system'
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
import { Loader2 } from 'lucide-vue-next'
import { useDesignStore } from '../stores/designStore'
import { ensureOpenPencilToolsRegistered } from '../services/designTools'
import DesignAiChat from './DesignAiChat.vue'

const { t } = useI18n()
const store = useDesignStore()
const editor = useEditor()

ensureOpenPencilToolsRegistered()
useEditorKeyboard()
useStudioShortcuts()

const canvasReady = ref(false)
const canvasError = ref<string | null>(null)

const svgPreview = computed(() => {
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

async function handleImportFig(file: File) {
  try {
    const imported = await store.importFigFromFile(file)
    toaster.success({ title: `已导入「${imported.name}」` })
  } catch (error) {
    toaster.error({
      title: '导入 .fig 失败',
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

onMounted(() => {
  void store.ensureHydrated()
})

onBeforeUnmount(() => {
  void store.saveActiveCanvas()
})
</script>

<template>
  <div class="flex h-full min-h-0 w-full overflow-hidden bg-background text-foreground">
    <!-- 左侧：Pages + Layers 面板 -->
    <StudioLayersPanel :document-name="store.activeCanvas?.name ?? t('design.title')" />

    <!-- 中间：Skia CanvasKit 画布 + 顶部操作栏 + 右键上下文菜单 + 底部悬浮胶囊工具栏 -->
    <div class="relative min-h-0 flex-1 overflow-hidden bg-muted/30">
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

      <!-- 顶部上下文快捷操作栏（布尔合并/编组/自动布局/反选/快捷键表） -->
      <div class="pointer-events-none absolute inset-x-0 top-3 z-20 flex justify-center">
        <StudioActionBar />
      </div>

      <!-- 官方风格底部悬浮胶囊工具栏 -->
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

    <!-- 右侧：Design / SVG / AI 检查器 -->
    <StudioInspectorPanel
      :svg-preview="svgPreview"
      @import-fig="handleImportFig"
      @export-fig="handleExportFig"
      @export-svg="handleExportSvg"
      @export-png="handleExportPng"
      @copy-svg="handleCopySvg"
    >
      <template #ai>
        <DesignAiChat />
      </template>
    </StudioInspectorPanel>
  </div>
</template>
