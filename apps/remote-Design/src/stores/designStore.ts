import '../bootstrapAssets'
import { computed, markRaw, reactive, ref, watch } from 'vue'
import { defineStore } from 'pinia'
import {
  createDefaultEditorState,
  createDocumentGraph,
  createEditor,
  type Editor,
  type EditorState,
} from '@open-pencil/core'
import { getCanvasKit } from '@open-pencil/core/canvaskit'
import { exportFigFile, parseFigFile, readFigFile } from '@open-pencil/core/io/formats/fig'
import { renderNodesToImage } from '@open-pencil/core/io/formats/raster'
import { renderNodesToSVG } from '@open-pencil/core/io/formats/svg'
import {
  OPENPENCIL_BRIDGE_KEY,
  type DesignNode,
  type OpenPencilBridge,
} from '../types/canvas'
import {
  base64ToArrayBuffer,
  bytesToBase64,
  loadPersistedCanvases,
  savePersistedCanvases,
  type PersistedCanvasRecord,
} from '../composables/useDesignPersistence'
import { listSemanticTokens, resolveColorInput, rgbaToHex } from '../services/designTokens'
import { getDesignStyleGuide } from '../services/designStyleGuides'
import { auditCurrentPageLayout } from '../services/layoutAudit'

function seedStarterGraph(editor: Editor) {
  const frameId = editor.createShape('FRAME', 120, 80, 560, 320, undefined, 'Hero Card')
  editor.updateNode(frameId, {
    cornerRadius: 24,
    fills: [{ type: 'SOLID', color: { r: 0.969, g: 0.949, b: 0.98, a: 1 }, opacity: 1, visible: true }],
    strokes: [
      {
        type: 'SOLID',
        color: { r: 0.79, g: 0.77, b: 0.82, a: 1 },
        weight: 1.5,
        opacity: 1,
        visible: true,
        align: 'INSIDE',
      },
    ],
  })

  const badgeId = editor.createShape('RECTANGLE', 44, 44, 88, 88, frameId, 'Icon Container')
  editor.updateNode(badgeId, {
    cornerRadius: 22,
    fills: [{ type: 'SOLID', color: { r: 0.404, g: 0.314, b: 0.643, a: 1 }, opacity: 1, visible: true }],
  })

  const starId = editor.createShape('STAR', 64, 64, 48, 48, frameId, 'AI Spark')
  editor.updateNode(starId, {
    pointCount: 4,
    starInnerRadius: 0.32,
    fills: [{ type: 'SOLID', color: { r: 1, g: 1, b: 1, a: 1 }, opacity: 1, visible: true }],
  })

  const titleId = editor.createShape('TEXT', 156, 56, 360, 36, frameId, 'Title')
  editor.updateNode(titleId, {
    text: 'OpenPencil Studio',
    fontSize: 28,
    fills: [{ type: 'SOLID', color: { r: 0.114, g: 0.106, b: 0.125, a: 1 }, opacity: 1, visible: true }],
  })

  const subtitleId = editor.createShape('TEXT', 156, 102, 360, 28, frameId, 'Subtitle')
  editor.updateNode(subtitleId, {
    text: 'Skia WebGL vector canvas powered by @open-pencil/vue',
    fontSize: 15,
    fills: [{ type: 'SOLID', color: { r: 0.286, g: 0.271, b: 0.31, a: 1 }, opacity: 1, visible: true }],
  })

  editor.select([frameId])
  editor.requestRender()
}

// @open-pencil/core 本身框架无关，必须传入 Vue reactive() 包装的 state，
// 这样 ToolbarRoot / LayerTreeRoot / Inspector 才能实时响应 activeTool、selectedIds、zoom、sceneVersion 变化
const initialGraph = createDocumentGraph('design', 'light')
const initialPageId = initialGraph.getPages()[0]?.id ?? ''
const sharedEditor: Editor = markRaw(
  createEditor({
    graph: initialGraph,
    state: reactive(createDefaultEditorState(initialPageId)) as EditorState,
  })
)

export function getDesignEditor(): Editor {
  return sharedEditor
}

export const useDesignStore = defineStore('openpencil-design', () => {
  const editor = sharedEditor
  const persisted = loadPersistedCanvases()

  const initialList: PersistedCanvasRecord[] =
    persisted && persisted.canvases.length > 0
      ? persisted.canvases
      : [
          {
            id: 'canvas-starter',
            name: 'Brand Icon & Card',
            updatedAt: Date.now(),
          },
        ]

  const canvases = ref<PersistedCanvasRecord[]>(initialList)
  const activeCanvasId = ref<string>(
    persisted?.activeCanvasId && initialList.some((c) => c.id === persisted.activeCanvasId)
      ? persisted.activeCanvasId
      : initialList[0].id
  )
  const hydrated = ref(false)
  const switching = ref(false)

  const activeCanvas = computed<PersistedCanvasRecord | null>(
    () => canvases.value.find((item) => item.id === activeCanvasId.value) ?? canvases.value[0] ?? null
  )

  const sortedCanvases = computed<PersistedCanvasRecord[]>(() =>
    canvases.value.toSorted((a, b) => {
      const pinDiff = Number(Boolean(b.isPinned)) - Number(Boolean(a.isPinned))
      if (pinDiff !== 0) return pinDiff
      return b.updatedAt - a.updatedAt
    })
  )

  function persistMetadata() {
    savePersistedCanvases({
      activeCanvasId: activeCanvasId.value,
      canvases: canvases.value,
    })
  }

  async function saveActiveCanvas(): Promise<void> {
    const current = activeCanvas.value
    if (!current || switching.value) return
    try {
      const bytes = await exportFigFile(editor.graph, { documentName: current.name })
      current.figBase64 = bytesToBase64(bytes)
      current.updatedAt = Date.now()
      persistMetadata()
    } catch {
      // 序列化异常时不阻塞编辑交互
    }
  }

  async function loadRecordIntoEditor(record: PersistedCanvasRecord): Promise<void> {
    switching.value = true
    try {
      if (record.figBase64) {
        const buffer = base64ToArrayBuffer(record.figBase64)
        const graph = await parseFigFile(buffer, { populate: 'all' })
        editor.replaceGraph(graph)
      } else {
        editor.replaceGraph(createDocumentGraph('design', 'light'))
        if (record.id === 'canvas-starter') {
          seedStarterGraph(editor)
        }
      }
      editor.state.documentName = record.name
      editor.clearSelection()
      editor.requestRender()
      editor.zoomToFit()
    } finally {
      switching.value = false
    }
  }

  async function ensureHydrated(): Promise<void> {
    if (hydrated.value) return
    hydrated.value = true
    const current = activeCanvas.value
    if (current) {
      await loadRecordIntoEditor(current)
    }
  }

  async function createCanvas(name: string): Promise<PersistedCanvasRecord> {
    await saveActiveCanvas()
    const record: PersistedCanvasRecord = {
      id: `canvas-${crypto.randomUUID().slice(0, 8)}`,
      name: name.trim() || `Canvas ${canvases.value.length + 1}`,
      updatedAt: Date.now(),
    }
    canvases.value = [record, ...canvases.value]
    activeCanvasId.value = record.id
    await loadRecordIntoEditor(record)
    await saveActiveCanvas()
    return record
  }

  async function selectCanvas(canvasId: string): Promise<void> {
    if (canvasId === activeCanvasId.value) return
    const target = canvases.value.find((item) => item.id === canvasId)
    if (!target) return
    await saveActiveCanvas()
    activeCanvasId.value = target.id
    persistMetadata()
    await loadRecordIntoEditor(target)
  }

  function renameCanvas(canvasId: string, newName: string): void {
    const trimmed = newName.trim()
    if (!trimmed) return
    const target = canvases.value.find((item) => item.id === canvasId)
    if (!target) return
    target.name = trimmed
    target.updatedAt = Date.now()
    if (canvasId === activeCanvasId.value) {
      editor.state.documentName = trimmed
    }
    persistMetadata()
  }

  function togglePinCanvas(canvasId: string): boolean {
    const target = canvases.value.find((item) => item.id === canvasId)
    if (!target) return false
    target.isPinned = !target.isPinned
    persistMetadata()
    return target.isPinned
  }

  async function deleteCanvas(canvasId: string): Promise<void> {
    const remaining = canvases.value.filter((item) => item.id !== canvasId)
    if (remaining.length === 0) {
      const fresh: PersistedCanvasRecord = {
        id: 'canvas-starter',
        name: 'Brand Icon & Card',
        updatedAt: Date.now(),
      }
      canvases.value = [fresh]
      activeCanvasId.value = fresh.id
      persistMetadata()
      await loadRecordIntoEditor(fresh)
      return
    }

    const deletingActive = canvasId === activeCanvasId.value
    canvases.value = remaining
    if (deletingActive) {
      activeCanvasId.value = remaining[0].id
      persistMetadata()
      await loadRecordIntoEditor(remaining[0])
    } else {
      persistMetadata()
    }
  }

  async function importFigFromFile(file: File): Promise<PersistedCanvasRecord> {
    await saveActiveCanvas()
    const graph = await readFigFile(file, { populate: 'all' })
    const name = file.name.replace(/\.fig$/i, '') || 'Imported Figma'
    const record: PersistedCanvasRecord = {
      id: `canvas-${crypto.randomUUID().slice(0, 8)}`,
      name,
      updatedAt: Date.now(),
    }
    canvases.value = [record, ...canvases.value]
    activeCanvasId.value = record.id
    switching.value = true
    try {
      editor.replaceGraph(graph)
      editor.state.documentName = name
      editor.clearSelection()
      editor.requestRender()
      editor.zoomToFit()
    } finally {
      switching.value = false
    }
    await saveActiveCanvas()
    return record
  }

  function getExportTargetIds(nodeId?: string, includeSelectionFallback = true): string[] {
    if (nodeId) return [nodeId]
    if (includeSelectionFallback) {
      const selected = Array.from(editor.state.selectedIds)
      if (selected.length > 0) return selected
    }
    return editor.getChildren(editor.state.currentPageId).map((node) => node.id)
  }

  function exportSvgMarkup(nodeId?: string, includeSelectionFallback = true): string {
    editor.layOutStaleCurrentPage()
    const ids = getExportTargetIds(nodeId, includeSelectionFallback)
    if (ids.length === 0) throw new Error('画布当前为空，无法导出 SVG')
    const svg = renderNodesToSVG(editor.graph, editor.state.currentPageId, ids, {
      xmlDeclaration: false,
      layerIds: true,
    })
    if (!svg) throw new Error('SVG 导出失败')
    return svg
  }

  async function exportPngDataUrl(
    nodeId?: string,
    scale = 2,
    includeSelectionFallback = true
  ): Promise<string> {
    editor.layOutStaleCurrentPage()
    const ids = getExportTargetIds(nodeId, includeSelectionFallback)
    if (ids.length === 0) throw new Error('画布当前为空，无法导出 PNG')
    const renderer = editor.renderer
    if (!renderer) throw new Error('Skia 渲染器尚未就绪，请先打开画布')
    const ck = await getCanvasKit()
    const bytes = renderNodesToImage(ck, renderer, editor.graph, editor.state.currentPageId, ids, {
      scale,
      format: 'PNG',
    })
    if (!bytes) throw new Error('PNG 光栅化失败')
    return `data:image/png;base64,${bytesToBase64(bytes)}`
  }

  async function exportFigBytes(): Promise<Uint8Array> {
    return exportFigFile(editor.graph, {
      documentName: activeCanvas.value?.name ?? 'OpenPencil',
    })
  }

  // 文档变动防抖落盘到本地 localStorage（.fig 格式）
  let saveTimer: ReturnType<typeof setTimeout> | undefined
  watch(
    () => editor.state.sceneVersion,
    () => {
      if (!hydrated.value || switching.value) return
      clearTimeout(saveTimer)
      saveTimer = setTimeout(() => {
        void saveActiveCanvas()
      }, 600)
    }
  )

  // 全局桥接：将 @open-pencil/core 活 Editor 直接暴露给 @kiriyama-agent/tool-sdk 插件
  const bridge: OpenPencilBridge = {
    listCanvases: () =>
      canvases.value.map((item) => ({
        id: item.id,
        name: item.name,
        width: 800,
        height: 520,
        nodeCount: item.id === activeCanvasId.value ? editor.getLayerTree().length : 0,
        updatedAt: item.updatedAt,
        active: item.id === activeCanvasId.value,
      })),
    inspectCanvas: () => {
      const current = activeCanvas.value
      if (!current) return null
      const layers = editor.getLayerTree()
      const nodes: DesignNode[] = layers.map(({ node }) => {
        const mappedType: DesignNode['type'] =
          node.type === 'FRAME'
            ? 'frame'
            : node.type === 'ELLIPSE'
              ? 'ellipse'
              : node.type === 'TEXT'
                ? 'text'
                : node.type === 'VECTOR' || node.type === 'STAR' || node.type === 'POLYGON'
                  ? 'path'
                  : 'rect'
        const entry: DesignNode = {
          id: node.id,
          parentId:
            node.parentId && node.parentId !== editor.state.currentPageId ? node.parentId : undefined,
          type: mappedType,
          name: node.name,
          x: node.x,
          y: node.y,
          width: node.width,
          height: node.height,
          fill: rgbaToHex(node.fills[0]?.color),
          stroke: rgbaToHex(node.strokes[0]?.color),
          strokeWidth: node.strokes[0]?.weight,
          radius: node.cornerRadius,
          opacity: node.opacity,
          text: node.text || undefined,
          fontSize: node.fontSize || undefined,
        }
        if (node.layoutMode && node.layoutMode !== 'NONE') {
          entry.layoutMode = node.layoutMode
          entry.itemSpacing = node.itemSpacing
          entry.paddingTop = node.paddingTop
          entry.paddingRight = node.paddingRight
          entry.paddingBottom = node.paddingBottom
          entry.paddingLeft = node.paddingLeft
        }
        return entry
      })
      const firstSelected = Array.from(editor.state.selectedIds)[0] ?? null
      return {
        id: current.id,
        name: current.name,
        width: 800,
        height: 520,
        background: '#ffffff',
        selectedNodeId: firstSelected,
        nodes,
      }
    },
    getTokens: () => listSemanticTokens(),
    getStyleGuide: (styleKey, forceReload) => getDesignStyleGuide(styleKey, forceReload),
    checkLayout: () => auditCurrentPageLayout(editor),
    upsertNodes: (incoming) => {
      const touched: DesignNode[] = []
      for (const item of incoming) {
        const existing = item.id ? editor.getNode(item.id) : undefined
        const resolvedParentId =
          item.parentId && editor.getNode(item.parentId) ? item.parentId : undefined
        const fillColor = resolveColorInput(item.fill)
        const strokeColor = resolveColorInput(item.stroke)
        const strokePatch = strokeColor
          ? {
              strokes: [
                {
                  type: 'SOLID' as const,
                  color: strokeColor,
                  weight: item.strokeWidth ?? 1,
                  opacity: 1,
                  visible: true,
                  align: 'INSIDE' as const,
                },
              ],
            }
          : {}
        const layoutPatch = {
          ...(item.layoutMode !== undefined ? { layoutMode: item.layoutMode } : {}),
          ...(item.itemSpacing !== undefined ? { itemSpacing: item.itemSpacing } : {}),
          ...(item.padding !== undefined
            ? {
                paddingTop: item.paddingTop ?? item.padding,
                paddingRight: item.paddingRight ?? item.padding,
                paddingBottom: item.paddingBottom ?? item.padding,
                paddingLeft: item.paddingLeft ?? item.padding,
              }
            : {
                ...(item.paddingTop !== undefined ? { paddingTop: item.paddingTop } : {}),
                ...(item.paddingRight !== undefined ? { paddingRight: item.paddingRight } : {}),
                ...(item.paddingBottom !== undefined ? { paddingBottom: item.paddingBottom } : {}),
                ...(item.paddingLeft !== undefined ? { paddingLeft: item.paddingLeft } : {}),
              }),
          ...(item.primaryAxisAlign !== undefined ? { primaryAxisAlign: item.primaryAxisAlign } : {}),
          ...(item.counterAxisAlign !== undefined ? { counterAxisAlign: item.counterAxisAlign } : {}),
        }

        if (existing) {
          if (resolvedParentId && existing.parentId !== resolvedParentId && resolvedParentId !== existing.id) {
            editor.reparentNodes([existing.id], resolvedParentId)
          }
          editor.updateNode(existing.id, {
            name: item.name ?? existing.name,
            x: item.x,
            y: item.y,
            width: item.width,
            height: item.height,
            cornerRadius: item.radius ?? existing.cornerRadius,
            opacity: item.opacity ?? existing.opacity,
            text: item.text ?? existing.text,
            fontSize: item.fontSize ?? existing.fontSize,
            ...(fillColor
              ? { fills: [{ type: 'SOLID', color: fillColor, opacity: 1, visible: true }] }
              : {}),
            ...strokePatch,
            ...layoutPatch,
          })
          touched.push({
            ...item,
            id: existing.id,
            parentId: resolvedParentId ?? (existing.parentId !== editor.state.currentPageId ? existing.parentId ?? undefined : undefined),
            name: item.name ?? existing.name,
          })
        } else {
          const shapeType =
            item.type === 'frame'
              ? 'FRAME'
              : item.type === 'ellipse'
                ? 'ELLIPSE'
                : item.type === 'text'
                  ? 'TEXT'
                  : item.type === 'path'
                    ? 'STAR'
                    : 'RECTANGLE'
          const id = editor.createShape(
            shapeType,
            item.x,
            item.y,
            item.width,
            item.height,
            resolvedParentId,
            item.name
          )
          editor.updateNode(id, {
            cornerRadius: item.radius ?? 0,
            opacity: item.opacity ?? 1,
            ...(item.text !== undefined ? { text: item.text } : {}),
            ...(item.fontSize !== undefined ? { fontSize: item.fontSize } : {}),
            ...(fillColor
              ? { fills: [{ type: 'SOLID', color: fillColor, opacity: 1, visible: true }] }
              : {}),
            ...strokePatch,
            ...layoutPatch,
          })
          touched.push({
            ...item,
            id,
            parentId: resolvedParentId,
            name: item.name ?? shapeType,
          })
        }
      }
      editor.layOutStaleCurrentPage()
      editor.requestRender()
      return touched
    },
    deleteNodes: (nodeIds) => {
      let removed = 0
      for (const id of nodeIds) {
        if (editor.getNode(id)) {
          editor.graph.deleteNode(id)
          removed += 1
        }
      }
      if (removed > 0) {
        editor.clearSelection()
        editor.requestRender()
      }
      return removed
    },
    // AI 工具未传 nodeId 时导出整张画布的所有顶层节点，避免误受当前单选图层影响只截出单个色块
    exportSvg: (_canvasId, nodeId) => exportSvgMarkup(nodeId, false),
    exportPng: (_canvasId, nodeId, scale = 2) => exportPngDataUrl(nodeId, scale, false),
  }

  ;(globalThis as Record<PropertyKey, unknown>)[OPENPENCIL_BRIDGE_KEY] = bridge

  return {
    editor,
    canvases,
    sortedCanvases,
    activeCanvasId,
    activeCanvas,
    ensureHydrated,
    createCanvas,
    selectCanvas,
    renameCanvas,
    togglePinCanvas,
    deleteCanvas,
    importFigFromFile,
    exportSvgMarkup,
    exportPngDataUrl,
    exportFigBytes,
  }
})
