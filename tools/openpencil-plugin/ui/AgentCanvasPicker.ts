import { computed, defineComponent, h, ref, type PropType } from 'vue'
import { ArkPopover } from '@agent/design-system'
import {
  defineUiExtension,
  type ComposerToolbarSlotContext,
  type PluginPromptAttachment,
  type PluginUiMountProps,
} from '@kiriyama-agent/plugin-tool/ui'
import { readWebCanvasManifest } from '../src/composables/useOpenPencilCanvases'

const OPENPENCIL_BRIDGE_KEY = Symbol.for('@agent/openpencil/bridge')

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

function getLiveBridge(): LiveOpenPencilBridgeLike | undefined {
  return (globalThis as Record<PropertyKey, unknown>)[OPENPENCIL_BRIDGE_KEY] as
    | LiveOpenPencilBridgeLike
    | undefined
}

async function listReferenceableCanvases(): Promise<CanvasPickerItem[]> {
  const bridge = getLiveBridge()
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
}): Promise<PluginPromptAttachment[]> {
  const bridge = getLiveBridge()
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

function renderPenToolIcon(className: string) {
  return h(
    'svg',
    {
      xmlns: 'http://www.w3.org/2000/svg',
      viewBox: '0 0 24 24',
      fill: 'none',
      stroke: 'currentColor',
      'stroke-width': '2',
      'stroke-linecap': 'round',
      'stroke-linejoin': 'round',
      class: className,
      'aria-hidden': 'true',
    },
    [
      h('path', {
        d: 'M15.707 21.293a1 1 0 0 1-1.414 0l-1.586-1.586a1 1 0 0 1 0-1.414l5.586-5.586a1 1 0 0 1 1.414 0l1.586 1.586a1 1 0 0 1 0 1.414z',
      }),
      h('path', {
        d: 'm18 13-1.375-6.874a1 1 0 0 0-.746-.776L3.235 2.028a1 1 0 0 0-1.207 1.207L5.35 15.879a1 1 0 0 0 .776.746L13 18',
      }),
      h('path', { d: 'm2.3 2.3 7.286 7.286' }),
      h('circle', { cx: '11', cy: '11', r: '2' }),
    ]
  )
}

function renderCheckIcon(className: string) {
  return h(
    'svg',
    {
      xmlns: 'http://www.w3.org/2000/svg',
      viewBox: '0 0 24 24',
      fill: 'none',
      stroke: 'currentColor',
      'stroke-width': '2',
      'stroke-linecap': 'round',
      'stroke-linejoin': 'round',
      class: className,
      'aria-hidden': 'true',
    },
    [h('path', { d: 'M20 6 9 17l-5-5' })]
  )
}

export const OpenPencilCanvasPicker = defineComponent({
  name: 'OpenPencilCanvasPicker',
  props: {
    pluginId: { type: String, required: true },
    appId: { type: String, required: true },
    slot: { type: String, required: true },
    config: { type: Object as PropType<Record<string, unknown>>, default: () => ({}) },
    context: {
      type: Object as PropType<ComposerToolbarSlotContext>,
      required: true,
    },
  },
  setup(props: PluginUiMountProps<ComposerToolbarSlotContext>) {
    const open = ref(false)
    const loading = ref(false)
    const canvases = ref<CanvasPickerItem[]>([])

    const selectedCount = computed(
      () =>
        props.context.contributions?.filter((item) => item.pluginId === props.pluginId).length ?? 0
    )

    async function handleOpenChange(details: { open: boolean }) {
      open.value = details.open
      if (!details.open) return
      loading.value = true
      try {
        canvases.value = await listReferenceableCanvases()
      } finally {
        loading.value = false
      }
    }

    function toggleCanvas(canvas: CanvasPickerItem) {
      const contributionId = `openpencil:${canvas.id}`
      props.context.toggleContribution({
        id: contributionId,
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

    return () =>
      h(
        ArkPopover.Root,
        {
          open: open.value,
          positioning: { placement: 'top-start', gutter: 6 },
          onOpenChange: handleOpenChange,
        },
        {
          default: () => [
            h(
              ArkPopover.Trigger,
              { asChild: true },
              {
                default: () =>
                  h(
                    'button',
                    {
                      type: 'button',
                      disabled: Boolean(props.context.disabled),
                      title: '引用 OpenPencil 画布',
                      class: [
                        'flex size-6 cursor-pointer items-center justify-center rounded-md transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40',
                        selectedCount.value > 0 ? 'text-primary' : 'text-muted-foreground',
                      ],
                    },
                    [renderPenToolIcon('size-3.5')]
                  ),
              }
            ),
            h(
              ArkPopover.Positioner,
              { class: 'z-50' },
              {
                default: () =>
                  h(
                    ArkPopover.Content,
                    {
                      class:
                        'w-64 rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg outline-none',
                    },
                    {
                      default: () => [
                        h(
                          'div',
                          {
                            class:
                              'mb-1 flex items-center justify-between px-2 py-1 text-[11px] font-medium text-muted-foreground',
                          },
                          [
                            h('span', '引用 OpenPencil 画布'),
                            h('span', { class: 'text-[10px] opacity-75' }, String(canvases.value.length)),
                          ]
                        ),
                        loading.value
                          ? h(
                              'div',
                              { class: 'px-2 py-3 text-center text-[11px] text-muted-foreground' },
                              '正在读取画布列表…'
                            )
                          : canvases.value.length === 0
                            ? h(
                                'div',
                                { class: 'px-2 py-3 text-center text-[11px] text-muted-foreground' },
                                '暂无可用画布，请先在 OpenPencil 中创建'
                              )
                            : h(
                                'div',
                                { class: 'max-h-52 space-y-0.5 overflow-y-auto' },
                                canvases.value.map((canvas) => {
                                  const isSelected = props.context.hasContribution(
                                    `openpencil:${canvas.id}`
                                  )
                                  const metaText = `${canvas.active ? '当前激活画布' : canvas.id}${
                                    canvas.nodeCount !== undefined ? ` · ${canvas.nodeCount} 图层` : ''
                                  }`
                                  return h(
                                    'button',
                                    {
                                      key: canvas.id,
                                      type: 'button',
                                      class:
                                        'flex w-full cursor-pointer items-center gap-2 rounded-lg px-2 py-1.5 text-left text-xs transition-colors hover:bg-accent hover:text-accent-foreground',
                                      onClick: () => toggleCanvas(canvas),
                                    },
                                    [
                                      renderPenToolIcon('size-3.5 shrink-0 text-primary'),
                                      h('div', { class: 'min-w-0 flex-1' }, [
                                        h(
                                          'div',
                                          { class: 'truncate font-medium text-foreground' },
                                          canvas.name
                                        ),
                                        h(
                                          'div',
                                          { class: 'truncate text-[10px] text-muted-foreground' },
                                          metaText
                                        ),
                                      ]),
                                      isSelected
                                        ? renderCheckIcon('size-3.5 shrink-0 text-primary')
                                        : null,
                                    ]
                                  )
                                })
                              ),
                      ],
                    }
                  ),
              }
            ),
          ],
        }
      )
  },
})

export const openpencilAgentCanvasPickerExtension = defineUiExtension<ComposerToolbarSlotContext>({
  id: 'agent-canvas-picker',
  slot: 'composer:toolbar',
  appIds: ['remote-agent'],
  order: 20,
  component: OpenPencilCanvasPicker,
})
