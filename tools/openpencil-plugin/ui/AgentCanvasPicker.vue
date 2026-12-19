<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ArkPopover } from '@agent/design-system'
import { useCapability, type PluginUiMountProps } from '@kiriyama-agent/plugin-tool/ui'
import { readWebCanvasManifest } from '../src/composables/useOpenPencilCanvases'

interface PromptAttachment {
  name: string
  mediaType: string
  dataUrl: string
  size: number
}

interface PromptContribution {
  id: string
  pluginId: string
  label: string
  tooltip?: string
  promptNote: string
  resolveAttachments?: () => Promise<PromptAttachment[]> | PromptAttachment[]
}

/** 仅声明本插件在 `composer:toolbar` 槽位中实际消费的最小结构化子类型 */
interface ComposerToolbarContextLike {
  readonly disabled?: boolean
  readonly contributions: readonly PromptContribution[]
  upsertContribution(item: PromptContribution): void
  removeContribution(id: string): void
  toggleContribution(item: PromptContribution): void
  hasContribution(id: string): boolean
}

const props = defineProps<PluginUiMountProps<ComposerToolbarContextLike>>()

const OPENPENCIL_BRIDGE_CAPABILITY_ID = 'com.kiriyama.openpencil.bridge'

interface CanvasPickerItem {
  id: string
  name: string
  active: boolean
  nodeCount?: number
  updatedAt?: number
}

interface LiveOpenPencilBridgeLike {
  listCanvases(): Array<{
    id: string
    name: string
    nodeCount: number
    updatedAt: number
    active: boolean
  }>
  exportPng?(canvasId?: string, nodeId?: string, scale?: number): Promise<string>
}

const liveBridge = useCapability<LiveOpenPencilBridgeLike>(OPENPENCIL_BRIDGE_CAPABILITY_ID)

async function listReferenceableCanvases(): Promise<CanvasPickerItem[]> {
  const bridge = liveBridge.value
  if (bridge) {
    return bridge.listCanvases().map((item) => ({
      id: item.id,
      name: item.name,
      active: item.active,
      nodeCount: item.nodeCount,
      updatedAt: item.updatedAt,
    }))
  }

  if (typeof window !== 'undefined' && 'agentBridge' in window) {
    const designBridge = (
      window as {
        agentBridge?: {
          design?: {
            loadManifest(): Promise<{
              activeCanvasId?: string | null
              canvases?: Array<{ id: string; name: string; updatedAt?: number }>
            } | null>
          }
        }
      }
    ).agentBridge?.design

    if (designBridge) {
      const manifest = await designBridge.loadManifest().catch(() => null)
      if (manifest && Array.isArray(manifest.canvases)) {
        return manifest.canvases.map((item) => ({
          id: item.id,
          name: item.name,
          active: item.id === manifest.activeCanvasId,
          updatedAt: item.updatedAt,
        }))
      }
    }
  }

  const parsed = readWebCanvasManifest()
  if (!parsed || !Array.isArray(parsed.canvases)) return []
  return parsed.canvases.map((item) => ({
    id: item.id,
    name: item.name,
    active: item.id === parsed.activeCanvasId,
    updatedAt: item.updatedAt,
  }))
}

async function captureActiveCanvasPng(canvas: {
  id: string
  name: string
}): Promise<PromptAttachment[]> {
  const bridge = liveBridge.value
  if (!bridge?.exportPng) return []
  const active = bridge.listCanvases().find((item) => item.id === canvas.id && item.active)
  if (!active || active.nodeCount === 0) return []

  try {
    const dataUrl = await bridge.exportPng(canvas.id, undefined, 1.5)
    const comma = dataUrl.indexOf(',')
    const size = comma >= 0 ? Math.round(((dataUrl.length - comma - 1) * 3) / 4) : 0
    return [
      {
        name: `${canvas.name}.png`,
        mediaType: 'image/png',
        dataUrl,
        size,
      },
    ]
  } catch {
    return []
  }
}

const open = ref(false)
const loading = ref(false)
const canvases = ref<CanvasPickerItem[]>([])

const selectedCount = computed(
  () => props.context.contributions?.filter((item) => item.pluginId === props.pluginId).length ?? 0
)

async function refreshCanvases() {
  loading.value = true
  try {
    canvases.value = await listReferenceableCanvases()
  } finally {
    loading.value = false
  }
}

watch(liveBridge, () => {
  if (open.value) {
    void refreshCanvases()
  }
})

async function handleOpenChange(details: { open: boolean }) {
  open.value = details.open
  if (!details.open) return
  await refreshCanvases()
}

function isSelected(canvasId: string): boolean {
  return props.context.hasContribution(`openpencil:${canvasId}`)
}

function toggleCanvas(canvas: CanvasPickerItem) {
  props.context.toggleContribution({
    id: `openpencil:${canvas.id}`,
    pluginId: props.pluginId,
    label: canvas.name,
    tooltip: `OpenPencil 画布：${canvas.name} (${canvas.id})`,
    promptNote:
      `OpenPencil 画布 "${canvas.name}" (canvasId: "${canvas.id}") — ` +
      `请调用 pencil_get_design_bundle({ canvasId: "${canvas.id}" }) 读取设计规格（tokens + 节点树摘要 + SVG），` +
      `若大画布深层节点已折叠，按需调用 pencil_query_nodes({ canvasId: "${canvas.id}", filter: { ancestorId: "..." } }) 读取局部精确属性，` +
      `或调用 pencil_export_asset({ canvasId: "${canvas.id}", format: "png" }) 获取高清预览图`,
    resolveAttachments: () => captureActiveCanvasPng(canvas),
  })
  open.value = false
}
</script>

<template>
  <ArkPopover.Root
    :open="open"
    :positioning="{ placement: 'top-start', gutter: 6 }"
    @open-change="handleOpenChange"
  >
    <ArkPopover.Trigger as-child>
      <button
        type="button"
        :disabled="Boolean(props.context.disabled)"
        title="引用 OpenPencil 画布"
        class="openpencil-picker-trigger flex size-6 cursor-pointer items-center justify-center rounded-md transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40"
        :class="selectedCount > 0 ? 'text-primary' : 'text-muted-foreground'"
      >
        <svg
          xmlns="http://www.w3.org/2000/svg"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="2"
          stroke-linecap="round"
          stroke-linejoin="round"
          class="size-3.5"
          aria-hidden="true"
        >
          <path
            d="M15.707 21.293a1 1 0 0 1-1.414 0l-1.586-1.586a1 1 0 0 1 0-1.414l5.586-5.586a1 1 0 0 1 1.414 0l1.586 1.586a1 1 0 0 1 0 1.414z"
          />
          <path
            d="m18 13-1.375-6.874a1 1 0 0 0-.746-.776L3.235 2.028a1 1 0 0 0-1.207 1.207L5.35 15.879a1 1 0 0 0 .776.746L13 18"
          />
          <path d="m2.3 2.3 7.286 7.286" />
          <circle cx="11" cy="11" r="2" />
        </svg>
      </button>
    </ArkPopover.Trigger>

    <ArkPopover.Positioner class="z-50">
      <ArkPopover.Content
        class="w-64 rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg outline-none"
      >
        <div
          class="mb-1 flex items-center justify-between px-2 py-1 text-[11px] font-medium text-muted-foreground"
        >
          <span>引用 OpenPencil 画布</span>
          <span class="text-[10px] opacity-75">{{ canvases.length }}</span>
        </div>

        <div v-if="loading" class="px-2 py-3 text-center text-[11px] text-muted-foreground">
          正在读取画布列表…
        </div>

        <div
          v-else-if="canvases.length === 0"
          class="px-2 py-3 text-center text-[11px] text-muted-foreground"
        >
          暂无可用画布，请先在 OpenPencil 中创建
        </div>

        <div v-else class="openpencil-canvas-list max-h-52 space-y-0.5 overflow-y-auto">
          <button
            v-for="canvas in canvases"
            :key="canvas.id"
            type="button"
            class="flex w-full cursor-pointer items-center gap-2 rounded-lg px-2 py-1.5 text-left text-xs transition-colors hover:bg-accent hover:text-accent-foreground"
            @click="toggleCanvas(canvas)"
          >
            <svg
              xmlns="http://www.w3.org/2000/svg"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
              class="size-3.5 shrink-0 text-primary"
              aria-hidden="true"
            >
              <path
                d="M15.707 21.293a1 1 0 0 1-1.414 0l-1.586-1.586a1 1 0 0 1 0-1.414l5.586-5.586a1 1 0 0 1 1.414 0l1.586 1.586a1 1 0 0 1 0 1.414z"
              />
              <path
                d="m18 13-1.375-6.874a1 1 0 0 0-.746-.776L3.235 2.028a1 1 0 0 0-1.207 1.207L5.35 15.879a1 1 0 0 0 .776.746L13 18"
              />
              <path d="m2.3 2.3 7.286 7.286" />
              <circle cx="11" cy="11" r="2" />
            </svg>

            <div class="min-w-0 flex-1">
              <div class="truncate font-medium text-foreground">{{ canvas.name }}</div>
              <div class="truncate text-[10px] text-muted-foreground">
                {{ canvas.active ? '当前激活画布' : canvas.id }}
                <template v-if="canvas.nodeCount !== undefined">
                  · {{ canvas.nodeCount }} 图层
                </template>
              </div>
            </div>

            <svg
              v-if="isSelected(canvas.id)"
              xmlns="http://www.w3.org/2000/svg"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
              class="size-3.5 shrink-0 text-primary"
              aria-hidden="true"
            >
              <path d="M20 6 9 17l-5-5" />
            </svg>
          </button>
        </div>
      </ArkPopover.Content>
    </ArkPopover.Positioner>
  </ArkPopover.Root>
</template>

<style scoped>
.openpencil-canvas-list {
  scrollbar-width: thin;
}
</style>
