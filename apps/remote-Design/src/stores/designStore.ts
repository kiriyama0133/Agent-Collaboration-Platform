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
import { createSVGNodes, renderNodesToSVG } from '@open-pencil/core/io/formats/svg'
import {
  OPENPENCIL_BRIDGE_KEY,
  type DeleteNodesReceipt,
  type DeleteNodesSkippedItem,
  type DesignBundleResult,
  type DesignBundleTreeNode,
  type DesignNode,
  type DesignNodeReceipt,
  type OpenPencilBridge,
  type OpenPencilPageSummary,
} from '../types/canvas'
import {
  base64ToArrayBuffer,
  bytesToBase64,
  deleteCanvasFigBytes,
  loadCanvasFigBytes,
  loadPersistedCanvases,
  loadPersistedCanvasesAsync,
  saveCanvasFigBytes,
  savePersistedCanvases,
  type PersistedCanvasRecord,
} from '../composables/useDesignPersistence'
import { getSemanticTokenPalette, resolveColorInput, rgbaToHex } from '../services/designTokens'
import { getDesignStyleGuide } from '../services/designStyleGuides'
import { auditCurrentPageLayout, measureTextMetrics } from '../services/layoutAudit'
import { createVectorNodeFromPathData, updateVectorNodePathData } from '../services/vectorPathBuilder'

function mapNodeType(rawType: string): DesignNode['type'] {
  if (rawType === 'FRAME') return 'frame'
  if (rawType === 'ELLIPSE') return 'ellipse'
  if (rawType === 'TEXT') return 'text'
  if (rawType === 'VECTOR' || rawType === 'STAR' || rawType === 'POLYGON') return 'path'
  return 'rect'
}

function countTreeNodes(nodes: DesignBundleTreeNode[]): number {
  let total = 0
  for (const node of nodes) {
    total += 1
    if (node.children) total += countTreeNodes(node.children)
  }
  return total
}

/**
 * 离屏 SVG → PNG 光栅化兜底：
 * 当用户切到 Agent 微前端导致 Design 页卸载、`editor.renderer`（Skia WebGL）被释放时，
 * 仍可直接基于活 `editor.graph` 导出的 SVG 在离屏 Canvas 上生成 PNG 预览，彻底告别“请先打开画布”。
 */
async function rasterizeSvgToPngDataUrl(svgMarkup: string, scale = 1.5): Promise<string> {
  if (typeof document === 'undefined' || typeof Image === 'undefined') {
    throw new Error('当前运行环境不支持离屏 PNG 渲染')
  }

  const widthMatch = /\bwidth="([\d.]+)"/i.exec(svgMarkup)
  const heightMatch = /\bheight="([\d.]+)"/i.exec(svgMarkup)
  const viewBoxMatch = /\bviewBox="[^"]*?([\d.]+)\s+([\d.]+)"/i.exec(svgMarkup)
  const rawW = Number(widthMatch?.[1] ?? viewBoxMatch?.[1] ?? 800)
  const rawH = Number(heightMatch?.[1] ?? viewBoxMatch?.[2] ?? 600)
  const safeScale = Math.min(3, Math.max(1, scale))
  const pixelW = Math.max(1, Math.min(2400, Math.round(rawW * safeScale)))
  const pixelH = Math.max(1, Math.min(2400, Math.round(rawH * safeScale)))

  const blob = new Blob([svgMarkup], { type: 'image/svg+xml;charset=utf-8' })
  const url = URL.createObjectURL(blob)

  try {
    const img = await new Promise<HTMLImageElement>((resolve, reject) => {
      const el = new Image()
      el.addEventListener('load', () => resolve(el), { once: true })
      el.addEventListener('error', () => reject(new Error('离屏 SVG 图像解码失败')), { once: true })
      el.src = url
    })

    const canvas = document.createElement('canvas')
    canvas.width = pixelW
    canvas.height = pixelH
    const ctx = canvas.getContext('2d')
    if (!ctx) throw new Error('无法获取离屏 Canvas 2D 上下文')
    ctx.drawImage(img, 0, 0, pixelW, pixelH)
    return canvas.toDataURL('image/png')
  } finally {
    URL.revokeObjectURL(url)
  }
}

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
  let hydratePromise: Promise<void> | null = null
  let savingInFlight = false
  let pendingResave = false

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

  /**
   * 串行将当前活画布以标准 `.fig` 二进制落盘到 IndexedDB（无 5MB 配额瓶颈）。
   * 若保存期间又发生新编辑，会在当前保存结束后自动补存一次，绝不丢失最后一笔改动。
   */
  async function saveActiveCanvas(): Promise<void> {
    const current = activeCanvas.value
    if (!current || switching.value) return
    if (savingInFlight) {
      pendingResave = true
      return
    }

    savingInFlight = true
    try {
      const targetId = current.id
      const targetName = current.name
      const bytes = await exportFigFile(editor.graph, { documentName: targetName })
      const saved = await saveCanvasFigBytes(targetId, bytes)
      if (!saved) {
        // 极端环境（无 IndexedDB）回退写入内存记录
        current.figBase64 = bytesToBase64(bytes)
      } else {
        delete current.figBase64
      }
      current.updatedAt = Date.now()
      persistMetadata()
    } catch (error) {
      console.error('[openpencil] 自动保存画布失败:', error)
    } finally {
      savingInFlight = false
      if (pendingResave) {
        pendingResave = false
        void saveActiveCanvas()
      }
    }
  }

  async function loadRecordIntoEditor(record: PersistedCanvasRecord): Promise<void> {
    switching.value = true
    try {
      let buffer = await loadCanvasFigBytes(record.id)
      // 兼容旧版 localStorage base64 数据，读取后自动迁移至 IndexedDB
      if (!buffer && record.figBase64) {
        buffer = base64ToArrayBuffer(record.figBase64)
        await saveCanvasFigBytes(record.id, new Uint8Array(buffer.slice(0)))
        delete record.figBase64
        persistMetadata()
      }

      if (buffer && buffer.byteLength > 0) {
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
    } catch (error) {
      console.error('[openpencil] 恢复画布失败，回退为空画布:', error)
      editor.replaceGraph(createDocumentGraph('design', 'light'))
      editor.state.documentName = record.name
      editor.requestRender()
    } finally {
      switching.value = false
    }
  }

  async function ensureHydrated(): Promise<void> {
    if (hydrated.value) return
    if (hydratePromise) return hydratePromise

    hydratePromise = (async () => {
      // 桌面端启动时先从原生磁盘 manifest.json 恢复权威画布清单
      const diskState = await loadPersistedCanvasesAsync()
      if (diskState && diskState.canvases.length > 0) {
        canvases.value = diskState.canvases
        activeCanvasId.value =
          diskState.activeCanvasId &&
          diskState.canvases.some((item) => item.id === diskState.activeCanvasId)
            ? diskState.activeCanvasId
            : diskState.canvases[0].id
      }

      const current = activeCanvas.value
      if (current) {
        await loadRecordIntoEditor(current)
      }
      hydrated.value = true
    })()

    try {
      await hydratePromise
    } finally {
      hydratePromise = null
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
    void deleteCanvasFigBytes(canvasId)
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

  async function importSvgFromFile(file: File): Promise<{ id: string; name: string }> {
    const svgText = await file.text()
    const cleanName = file.name.replace(/\.svg$/i, '') || 'Imported SVG'
    const existing = editor.getChildren(editor.state.currentPageId)
    const offsetX =
      existing.length > 0
        ? Math.round(Math.max(...existing.map((node) => node.x + node.width)) + 48)
        : 80
    const created = createSVGNodes(editor.graph, editor.state.currentPageId, svgText, {
      name: cleanName,
      x: offsetX,
      y: 80,
    })
    if (!created) {
      throw new Error('SVG 解析失败，请确认文件包含有效 SVG 标记')
    }
    editor.select([created.id])
    editor.requestRender()
    editor.zoomToFit()
    await saveActiveCanvas()
    return { id: created.id, name: created.name || cleanName }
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
    if (renderer) {
      const ck = await getCanvasKit()
      const bytes = renderNodesToImage(ck, renderer, editor.graph, editor.state.currentPageId, ids, {
        scale,
        format: 'PNG',
      })
      if (bytes) {
        return `data:image/png;base64,${bytesToBase64(bytes)}`
      }
    }

    // Skia WebGL 画布卸载时（例如已切到 Agent 页），无缝走离屏 SVG → PNG 光栅化
    const svg = renderNodesToSVG(editor.graph, editor.state.currentPageId, ids, {
      xmlDeclaration: false,
      layerIds: true,
    })
    if (!svg) throw new Error('PNG 光栅化失败')
    return rasterizeSvgToPngDataUrl(svg, scale)
  }

  async function exportFigBytes(): Promise<Uint8Array> {
    return exportFigFile(editor.graph, {
      documentName: activeCanvas.value?.name ?? 'OpenPencil',
    })
  }

  // 文档变动防抖落盘到 IndexedDB（.fig 格式）
  let saveTimer: ReturnType<typeof setTimeout> | undefined
  function scheduleSave(immediate = false) {
    if (!hydrated.value || switching.value) return
    clearTimeout(saveTimer)
    if (immediate) {
      void saveActiveCanvas()
      return
    }
    saveTimer = setTimeout(() => {
      void saveActiveCanvas()
    }, 350)
  }

  watch(
    () => editor.state.sceneVersion,
    () => {
      scheduleSave(false)
    }
  )

  if (typeof window !== 'undefined') {
    window.addEventListener('beforeunload', () => {
      scheduleSave(true)
    })
    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState === 'hidden') {
        scheduleSave(true)
      }
    })
  }

  function assertTargetCanvas(canvasId?: string): PersistedCanvasRecord {
    const current = activeCanvas.value
    if (!current) {
      throw new Error('当前没有激活的 OpenPencil 画布')
    }
    if (!canvasId || canvasId === current.id) {
      return current
    }
    const exists = canvases.value.find((item) => item.id === canvasId)
    if (!exists) {
      const available = canvases.value.map((item) => `${item.id} (${item.name})`).join(', ')
      throw new Error(`目标画布 "${canvasId}" 不存在。可用画布：${available}`)
    }
    throw new Error(
      `目标画布 "${canvasId}" (${exists.name}) 当前未激活；当前激活画布为 "${current.id}" (${current.name})。请省略 canvasId 以编辑当前画布，或先切换画布后再操作。`
    )
  }

  function getWorldOrigin(nodeId?: string): { x: number; y: number } {
    let x = 0
    let y = 0
    let cursorId = nodeId
    const pageId = editor.state.currentPageId
    while (cursorId && cursorId !== pageId) {
      const node = editor.getNode(cursorId)
      if (!node) break
      x += node.x
      y += node.y
      cursorId = node.parentId ?? undefined
    }
    return { x, y }
  }

  function isDescendantOf(nodeId: string, ancestorId: string): boolean {
    let cursorId = editor.getNode(nodeId)?.parentId ?? undefined
    const pageId = editor.state.currentPageId
    while (cursorId && cursorId !== pageId) {
      if (cursorId === ancestorId) return true
      cursorId = editor.getNode(cursorId)?.parentId ?? undefined
    }
    return false
  }

  function readNodeReceipt(nodeId: string, warnings?: string[]): DesignNodeReceipt | null {
    const node = editor.getNode(nodeId)
    if (!node) return null
    const pageId = editor.state.currentPageId
    const parentId = node.parentId && node.parentId !== pageId ? node.parentId : undefined
    const parentOrigin = getWorldOrigin(parentId)
    const children = editor.getChildren(node.id)

    const receipt: DesignNodeReceipt = {
      id: node.id,
      parentId,
      type: mapNodeType(node.type),
      name: node.name,
      x: Math.round(node.x * 100) / 100,
      y: Math.round(node.y * 100) / 100,
      worldX: Math.round((parentOrigin.x + node.x) * 100) / 100,
      worldY: Math.round((parentOrigin.y + node.y) * 100) / 100,
      width: Math.round(node.width * 100) / 100,
      height: Math.round(node.height * 100) / 100,
      fill: rgbaToHex(node.fills[0]?.color),
      stroke: rgbaToHex(node.strokes[0]?.color),
      strokeWidth: node.strokes[0]?.weight,
      strokeAlign: node.strokes[0]?.align,
      radius: node.cornerRadius,
      opacity: node.opacity,
      text: node.text || undefined,
      fontSize: node.fontSize || undefined,
    }
    if (node.layoutMode && node.layoutMode !== 'NONE') {
      receipt.layoutMode = node.layoutMode
      receipt.itemSpacing = node.itemSpacing
      receipt.paddingTop = node.paddingTop
      receipt.paddingRight = node.paddingRight
      receipt.paddingBottom = node.paddingBottom
      receipt.paddingLeft = node.paddingLeft
    }
    if (children.length > 0) {
      receipt.childIds = children.map((child) => child.id)
    }
    if (node.vectorNetwork) {
      receipt.vectorVertexCount = node.vectorNetwork.vertices.length
    }
    if (warnings && warnings.length > 0) {
      receipt.warnings = warnings
    }
    return receipt
  }

  function listActivePages(): OpenPencilPageSummary[] {
    const currentPageId = editor.state.currentPageId
    return editor.getPages().map((page) => ({
      id: page.id,
      name: page.name,
      active: page.id === currentPageId,
      nodeCount: editor.getChildren(page.id).length,
    }))
  }

  function computeContentBounds(): { minX: number; minY: number; width: number; height: number } {
    const topNodes = editor.getChildren(editor.state.currentPageId)
    if (topNodes.length === 0) {
      return { minX: 0, minY: 0, width: 0, height: 0 }
    }
    let minX = Number.POSITIVE_INFINITY
    let minY = Number.POSITIVE_INFINITY
    let maxX = Number.NEGATIVE_INFINITY
    let maxY = Number.NEGATIVE_INFINITY
    for (const node of topNodes) {
      minX = Math.min(minX, node.x)
      minY = Math.min(minY, node.y)
      maxX = Math.max(maxX, node.x + node.width)
      maxY = Math.max(maxY, node.y + node.height)
    }
    return {
      minX: Math.round(minX),
      minY: Math.round(minY),
      width: Math.round(Math.max(0, maxX - minX)),
      height: Math.round(Math.max(0, maxY - minY)),
    }
  }

  /**
   * 紧凑层级树：省略冗余默认值（parentId、radius=0、opacity=1、非文本 fontSize、全 0 padding），
   * 让 25+ 节点的完整页面也能在单次工具返回（< 8000 字符）内完整交付，避免被截断后反复补查。
   */
  function buildBundleTree(parentId: string): DesignBundleTreeNode[] {
    return editor.getChildren(parentId).map((node) => {
      const mappedType = mapNodeType(node.type)
      const entry: DesignBundleTreeNode = {
        id: node.id,
        type: mappedType,
        name: node.name,
        x: Math.round(node.x * 100) / 100,
        y: Math.round(node.y * 100) / 100,
        width: Math.round(node.width * 100) / 100,
        height: Math.round(node.height * 100) / 100,
      }

      const fill = rgbaToHex(node.fills[0]?.color)
      if (fill) entry.fill = fill

      const stroke = rgbaToHex(node.strokes[0]?.color)
      if (stroke) {
        entry.stroke = stroke
        entry.strokeWidth = Math.round((node.strokes[0]?.weight ?? 1) * 100) / 100
        if (node.strokes[0]?.align && node.strokes[0].align !== 'INSIDE') {
          entry.strokeAlign = node.strokes[0].align
        }
      }

      if (node.cornerRadius > 0) entry.radius = Math.round(node.cornerRadius * 100) / 100
      if (node.opacity < 0.999) entry.opacity = Math.round(node.opacity * 100) / 100

      if (mappedType === 'text') {
        if (node.text) entry.text = node.text
        if (node.fontSize) entry.fontSize = Math.round(node.fontSize * 100) / 100
      }

      if (node.layoutMode && node.layoutMode !== 'NONE') {
        entry.layoutMode = node.layoutMode
        if (node.itemSpacing) entry.itemSpacing = node.itemSpacing
        if (node.paddingTop || node.paddingRight || node.paddingBottom || node.paddingLeft) {
          entry.padding = [node.paddingTop, node.paddingRight, node.paddingBottom, node.paddingLeft]
        }
      }

      const children = buildBundleTree(node.id)
      if (children.length > 0) {
        entry.children = children
      }
      return entry
    })
  }

  // 全局桥接：将 @open-pencil/core 活 Editor 直接暴露给 @kiriyama-agent/tool-sdk 插件
  const bridge: OpenPencilBridge = {
    listCanvases: () => {
      const activePages = listActivePages()
      return canvases.value.map((item) => ({
        id: item.id,
        name: item.name,
        nodeCount: item.id === activeCanvasId.value ? editor.getLayerTree().length : 0,
        updatedAt: item.updatedAt,
        active: item.id === activeCanvasId.value,
        ...(item.id === activeCanvasId.value ? { pages: activePages } : {}),
      }))
    },
    inspectCanvas: (canvasId) => {
      const current = assertTargetCanvas(canvasId)
      const layers = editor.getLayerTree()
      const nodes: DesignNode[] = layers.map(({ node }) => {
        const entry: DesignNode = {
          id: node.id,
          parentId:
            node.parentId && node.parentId !== editor.state.currentPageId ? node.parentId : undefined,
          type: mapNodeType(node.type),
          name: node.name,
          x: node.x,
          y: node.y,
          width: node.width,
          height: node.height,
          fill: rgbaToHex(node.fills[0]?.color),
          stroke: rgbaToHex(node.strokes[0]?.color),
          strokeWidth: node.strokes[0]?.weight,
          strokeAlign: node.strokes[0]?.align,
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
      const pages = listActivePages()
      const activePage = pages.find((page) => page.active)
      return {
        id: current.id,
        name: current.name,
        infiniteCanvas: true,
        activePageId: editor.state.currentPageId,
        activePageName: activePage?.name ?? 'Page 1',
        pages,
        contentBounds: computeContentBounds(),
        selectedNodeId: firstSelected,
        nodes,
      }
    },
    getDesignBundle: (options = {}): DesignBundleResult => {
      const current = assertTargetCanvas(options.canvasId)
      editor.layOutStaleCurrentPage()
      const pages = listActivePages()
      const activePage = pages.find((page) => page.active)

      let tree: DesignBundleTreeNode[]
      if (options.nodeId) {
        const root = editor.getNode(options.nodeId)
        if (!root) {
          throw new Error(`节点 "${options.nodeId}" 不存在`)
        }
        const rootParent = root.parentId ?? editor.state.currentPageId
        tree = buildBundleTree(rootParent).filter((item) => item.id === options.nodeId)
      } else {
        tree = buildBundleTree(editor.state.currentPageId)
      }

      let svg: string | undefined
      if (options.includeSvg !== false) {
        try {
          svg = exportSvgMarkup(options.nodeId, false)
        } catch {
          svg = undefined
        }
      }

      const palette = getSemanticTokenPalette()
      const compactTokens: Record<string, string> = {}
      for (const item of palette.tokens) {
        compactTokens[item.token] = item.hex
      }

      return {
        canvas: {
          id: current.id,
          name: current.name,
          activePageId: editor.state.currentPageId,
          activePageName: activePage?.name ?? 'Page 1',
          contentBounds: computeContentBounds(),
        },
        theme: palette.theme,
        tokens: compactTokens,
        nodeCount: countTreeNodes(tree),
        tree,
        svg,
      }
    },
    createPage: async (name, switchTo = true) => {
      const pageId = editor.addPage(name?.trim() || undefined)
      if (switchTo) {
        await editor.switchPage(pageId)
      }
      editor.requestRender()
      scheduleSave(true)
      const pages = listActivePages()
      const created = pages.find((page) => page.id === pageId)
      return {
        id: pageId,
        name: created?.name ?? name ?? 'New Page',
        active: pageId === editor.state.currentPageId,
        pages,
      }
    },
    switchTarget: async (target) => {
      if (target.canvasId && target.canvasId !== activeCanvasId.value) {
        const exists = canvases.value.find((item) => item.id === target.canvasId)
        if (!exists) {
          const available = canvases.value.map((item) => `${item.id} (${item.name})`).join(', ')
          throw new Error(`canvas_not_found: 画布 "${target.canvasId}" 不存在。可用画布：${available}`)
        }
        await selectCanvas(target.canvasId)
      }
      if (target.pageId && target.pageId !== editor.state.currentPageId) {
        const pages = editor.getPages()
        const targetPage = pages.find((page) => page.id === target.pageId)
        if (!targetPage) {
          const available = pages.map((page) => `${page.id} (${page.name})`).join(', ')
          throw new Error(`page_not_found: 页面 "${target.pageId}" 不存在。可用页面：${available}`)
        }
        await editor.switchPage(targetPage.id)
        editor.zoomToFit()
      }
      const current = activeCanvas.value!
      const pages = listActivePages()
      const activePage = pages.find((page) => page.active)
      return {
        canvasId: current.id,
        canvasName: current.name,
        pageId: editor.state.currentPageId,
        pageName: activePage?.name ?? 'Page 1',
        pages,
      }
    },
    getNodes: (nodeIds, canvasId) => {
      assertTargetCanvas(canvasId)
      editor.layOutStaleCurrentPage()
      const nodes: DesignNodeReceipt[] = []
      const notFoundIds: string[] = []
      for (const id of nodeIds) {
        const receipt = readNodeReceipt(id)
        if (receipt) nodes.push(receipt)
        else notFoundIds.push(id)
      }
      return { nodes, notFoundIds }
    },
    getTokens: () => getSemanticTokenPalette(),
    getStyleGuide: (styleKey, forceReload) => getDesignStyleGuide(styleKey, forceReload),
    measureText: (text, fontSize, maxWidth) => measureTextMetrics(text, fontSize, maxWidth),
    checkLayout: (canvasId, options) => {
      assertTargetCanvas(canvasId)
      return auditCurrentPageLayout(editor, options)
    },
    upsertNodes: (incoming, canvasId) => {
      assertTargetCanvas(canvasId)
      const touchedRecords: Array<{ id: string; warnings: string[] }> = []
      // 支持同一批次内先建父节点再建子节点：临时 id（如 "shell-1"）自动映射到刚创建的真实节点 ID
      const batchIdAliases = new Map<string, string>()

      for (const item of incoming) {
        const warnings: string[] = []
        const existing = item.id ? editor.getNode(item.id) : undefined
        const mappedParentId = item.parentId
          ? (batchIdAliases.get(item.parentId) ?? item.parentId)
          : undefined

        if (mappedParentId && !editor.getNode(mappedParentId)) {
          throw new Error(
            `节点 "${item.name ?? item.id ?? item.type}" 指定的 parentId "${item.parentId}" 不存在，请先创建父容器或检查 ID。`
          )
        }
        const resolvedParentId = mappedParentId
          ? mappedParentId
          : existing?.parentId && existing.parentId !== editor.state.currentPageId
            ? existing.parentId
            : undefined

        // 显式坐标空间：默认 local（相对父节点）；absolute 时减去父节点世界坐标一次，绝不双减
        const coordSpace = item.coordinateSpace ?? 'local'
        const parentOrigin =
          coordSpace === 'absolute' && resolvedParentId
            ? getWorldOrigin(resolvedParentId)
            : { x: 0, y: 0 }
        const localX = item.x - parentOrigin.x
        const localY = item.y - parentOrigin.y

        // Auto Layout 冲突显式提醒
        if (resolvedParentId) {
          const parentNode = editor.getNode(resolvedParentId)
          if (
            parentNode &&
            parentNode.layoutMode !== 'NONE' &&
            item.layoutPositioning !== 'ABSOLUTE' &&
            (item.x !== 0 || item.y !== 0)
          ) {
            warnings.push(
              `Parent "${parentNode.name}" uses Auto Layout (${parentNode.layoutMode}); manual x/y (${item.x},${item.y}) was reflowed by Auto Layout. Pass layoutPositioning="ABSOLUTE" to pin manually.`
            )
          }
        }

        const fillTrimmed = item.fill?.trim().toLowerCase()
        const fillColor =
          fillTrimmed === 'none' || fillTrimmed === 'transparent' ? null : resolveColorInput(item.fill)
        if (item.fill && fillTrimmed !== 'none' && fillTrimmed !== 'transparent' && !fillColor) {
          warnings.push(`Unrecognized fill color "${item.fill}"; fill was not updated.`)
        }

        const strokeTrimmed = item.stroke?.trim().toLowerCase()
        const strokeColor =
          strokeTrimmed === 'none' || strokeTrimmed === 'transparent' ? null : resolveColorInput(item.stroke)
        if (item.stroke && strokeTrimmed !== 'none' && strokeTrimmed !== 'transparent' && !strokeColor) {
          warnings.push(`Unrecognized stroke color "${item.stroke}"; stroke was not updated.`)
        }

        const fillPatch =
          fillTrimmed === 'none' || fillTrimmed === 'transparent'
            ? { fills: [] }
            : fillColor
              ? { fills: [{ type: 'SOLID' as const, color: fillColor, opacity: 1, visible: true }] }
              : {}

        const strokePatch =
          strokeTrimmed === 'none' || strokeTrimmed === 'transparent'
            ? { strokes: [] }
            : strokeColor
              ? {
                  strokes: [
                    {
                      type: 'SOLID' as const,
                      color: strokeColor,
                      weight: item.strokeWidth ?? 1,
                      opacity: 1,
                      visible: true,
                      align: item.strokeAlign ?? 'INSIDE',
                    },
                  ],
                }
              : {}

        const layoutPatch = {
          ...(item.layoutMode !== undefined ? { layoutMode: item.layoutMode } : {}),
          ...(item.layoutPositioning !== undefined
            ? { layoutPositioning: item.layoutPositioning }
            : {}),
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
          if (
            item.layoutMode &&
            item.layoutMode !== 'NONE' &&
            existing.layoutMode === 'NONE' &&
            editor.getChildren(existing.id).length > 0
          ) {
            warnings.push(
              `Enabled Auto Layout (${item.layoutMode}) on "${existing.name}" which already has ${editor.getChildren(existing.id).length} children; children were reflowed.`
            )
          }
          if (
            mappedParentId &&
            existing.parentId !== mappedParentId &&
            mappedParentId !== existing.id
          ) {
            editor.reparentNodes([existing.id], mappedParentId)
          }
          editor.updateNode(existing.id, {
            name: item.name ?? existing.name,
            x: localX,
            y: localY,
            width: item.width,
            height: item.height,
            cornerRadius: item.radius ?? existing.cornerRadius,
            opacity: item.opacity ?? existing.opacity,
            text: item.text ?? existing.text,
            fontSize: item.fontSize ?? existing.fontSize,
            ...fillPatch,
            ...strokePatch,
            ...layoutPatch,
          })
          if (item.type === 'path' && item.pathData) {
            updateVectorNodePathData(editor, existing.id, item.width, item.height, item.pathData, {
              fill: item.fill,
              stroke: item.stroke,
              strokeWidth: item.strokeWidth,
              strokeAlign: item.strokeAlign,
              viewBox: item.viewBox,
            })
          }
          touchedRecords.push({ id: existing.id, warnings })
        } else if (item.type === 'path' && item.pathData) {
          const id = createVectorNodeFromPathData(editor, {
            x: localX,
            y: localY,
            width: item.width,
            height: item.height,
            parentId: resolvedParentId,
            name: item.name,
            opacity: item.opacity,
            pathData: item.pathData,
            options: {
              fill: item.fill,
              stroke: item.stroke,
              strokeWidth: item.strokeWidth,
              strokeAlign: item.strokeAlign,
              viewBox: item.viewBox,
            },
          })
          if (item.layoutPositioning !== undefined) {
            editor.updateNode(id, { layoutPositioning: item.layoutPositioning })
          }
          if (item.id) batchIdAliases.set(item.id, id)
          touchedRecords.push({ id, warnings })
        } else {
          const shapeType =
            item.type === 'frame'
              ? 'FRAME'
              : item.type === 'ellipse'
                ? 'ELLIPSE'
                : item.type === 'text'
                  ? 'TEXT'
                  : item.type === 'path'
                    ? 'VECTOR'
                    : 'RECTANGLE'
          const id = editor.createShape(
            shapeType,
            localX,
            localY,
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
            ...fillPatch,
            ...strokePatch,
            ...layoutPatch,
          })
          if (item.id) batchIdAliases.set(item.id, id)
          touchedRecords.push({ id, warnings })
        }
      }

      // 先跑完 Auto Layout，再从 SceneGraph 回读每个节点的真实最终落盘快照
      editor.layOutStaleCurrentPage()
      editor.requestRender()
      scheduleSave(true)

      const receipts: DesignNodeReceipt[] = []
      for (const { id, warnings } of touchedRecords) {
        const snapshot = readNodeReceipt(id, warnings)
        if (snapshot) receipts.push(snapshot)
      }
      return receipts
    },
    duplicateNode: (nodeId, offsetX, offsetY, options = {}) => {
      assertTargetCanvas(options.canvasId)
      const source = editor.getNode(nodeId)
      if (!source) {
        throw new Error(`节点 "${nodeId}" 不存在，无法复制`)
      }
      if (options.parentId && !editor.getNode(options.parentId)) {
        throw new Error(`目标父容器 "${options.parentId}" 不存在`)
      }
      const targetParentId = options.parentId ?? source.parentId ?? editor.state.currentPageId
      const count = Math.max(1, Math.min(20, Math.floor(options.count ?? 1)))
      const createdIds: string[] = []

      for (let i = 1; i <= count; i += 1) {
        const clone = editor.duplicateNode(source, targetParentId, {
          x: source.x + offsetX * i,
          y: source.y + offsetY * i,
        })
        if (clone) createdIds.push(clone.id)
      }

      editor.layOutStaleCurrentPage()
      editor.requestRender()
      scheduleSave(true)

      const receipts: DesignNodeReceipt[] = []
      for (const id of createdIds) {
        const snapshot = readNodeReceipt(id)
        if (snapshot) receipts.push(snapshot)
      }
      return receipts
    },
    arrangeGrid: (nodeIds, options, canvasId) => {
      assertTargetCanvas(canvasId)
      const columns = Math.max(1, Math.floor(options.columns))
      const nodes = nodeIds.map((id) => {
        const node = editor.getNode(id)
        if (!node) throw new Error(`网格排布失败：节点 "${id}" 不存在`)
        return node
      })
      if (nodes.length === 0) return []

      const originX = options.originX ?? nodes[0].x
      const originY = options.originY ?? nodes[0].y
      const cellW = options.cellW ?? Math.max(...nodes.map((n) => n.width))
      const cellH = options.cellH ?? Math.max(...nodes.map((n) => n.height))

      for (let idx = 0; idx < nodes.length; idx += 1) {
        const col = idx % columns
        const row = Math.floor(idx / columns)
        const target = nodes[idx]
        editor.updateNode(target.id, {
          x: originX + col * (cellW + options.gapX),
          y: originY + row * (cellH + options.gapY),
        })
      }

      editor.layOutStaleCurrentPage()
      editor.requestRender()
      scheduleSave(true)

      const receipts: DesignNodeReceipt[] = []
      for (const node of nodes) {
        const snapshot = readNodeReceipt(node.id)
        if (snapshot) receipts.push(snapshot)
      }
      return receipts
    },
    createComponent: (nodeId, name, canvasId) => {
      assertTargetCanvas(canvasId)
      const source = editor.getNode(nodeId)
      if (!source) throw new Error(`节点 "${nodeId}" 不存在，无法创建组件`)
      editor.select([source.id])
      editor.createComponentFromSelection()
      const createdId = Array.from(editor.state.selectedIds)[0] ?? source.id
      if (name?.trim()) {
        editor.renameNode(createdId, name.trim())
      }
      editor.requestRender()
      scheduleSave(true)
      const receipt = readNodeReceipt(createdId)
      if (!receipt) throw new Error(`创建组件后无法读取节点 "${createdId}"`)
      return receipt
    },
    instantiateComponent: (componentId, x, y, options = {}) => {
      assertTargetCanvas(options.canvasId)
      if (!editor.getNode(componentId)) {
        throw new Error(`组件 "${componentId}" 不存在`)
      }
      if (options.parentId && !editor.getNode(options.parentId)) {
        throw new Error(`目标父容器 "${options.parentId}" 不存在`)
      }
      const instanceId = editor.createInstanceFromComponent(componentId, x, y, options.parentId)
      if (!instanceId) {
        throw new Error(`无法从节点 "${componentId}" 创建实例，请确认该节点已是 Component`)
      }
      editor.layOutStaleCurrentPage()
      editor.requestRender()
      scheduleSave(true)
      const receipt = readNodeReceipt(instanceId)
      if (!receipt) throw new Error(`创建实例后无法读取节点 "${instanceId}"`)
      return receipt
    },
    deleteNodes: (nodeIds, canvasId): DeleteNodesReceipt => {
      assertTargetCanvas(canvasId)
      const uniqueIds = Array.from(new Set(nodeIds))
      const existingBefore = new Set(uniqueIds.filter((id) => Boolean(editor.getNode(id))))
      const removedIds: string[] = []
      const skipped: DeleteNodesSkippedItem[] = []

      for (const id of uniqueIds) {
        if (!existingBefore.has(id)) {
          skipped.push({ id, reason: 'not_found' })
          continue
        }
        const coveredByParent = Array.from(existingBefore).some(
          (otherId) => otherId !== id && isDescendantOf(id, otherId)
        )
        if (coveredByParent) {
          skipped.push({ id, reason: 'deleted_with_parent' })
          continue
        }
        if (editor.getNode(id)) {
          editor.graph.deleteNode(id)
          removedIds.push(id)
        }
      }

      if (removedIds.length > 0) {
        editor.clearSelection()
        editor.requestRender()
        scheduleSave(true)
      }
      return {
        removedCount: removedIds.length,
        removedIds,
        skipped,
      }
    },
    // AI 工具未传 nodeId 时导出整张画布的所有顶层节点，避免误受当前单选图层影响只截出单个色块
    exportSvg: (canvasId, nodeId) => {
      assertTargetCanvas(canvasId)
      return exportSvgMarkup(nodeId, false)
    },
    exportPng: (canvasId, nodeId, scale = 2) => {
      assertTargetCanvas(canvasId)
      return exportPngDataUrl(nodeId, scale, false)
    },
  }

  ;(globalThis as Record<PropertyKey, unknown>)[OPENPENCIL_BRIDGE_KEY] = bridge

  return {
    editor,
    canvases,
    sortedCanvases,
    activeCanvasId,
    activeCanvas,
    ensureHydrated,
    saveActiveCanvas,
    createCanvas,
    selectCanvas,
    renameCanvas,
    togglePinCanvas,
    deleteCanvas,
    importFigFromFile,
    importSvgFromFile,
    exportSvgMarkup,
    exportPngDataUrl,
    exportFigBytes,
  }
})
