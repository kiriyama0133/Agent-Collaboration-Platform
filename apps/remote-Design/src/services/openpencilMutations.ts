import type { Editor } from '@open-pencil/core'
import type {
  DesignLayoutSizing,
  DesignMutationBatchResult,
  DesignMutationOptions,
  DesignNodeCreateInput,
  DesignNodePatchInput,
  DesignNodeReceipt,
  DesignNodeSummaryItem,
  DesignNodeType,
  DesignNodeUpsertInput,
  DesignQueryNodeType,
  DesignResponseMode,
  DuplicateNodeOptions,
  DuplicateNodeResult,
  QueryNodesOptions,
  QueryNodesResult,
  ReparentMoveInput,
} from '../types/canvas'
import { resolveColorInput, rgbaToHex } from './designTokens'
import { createVectorNodeFromPathData, updateVectorNodePathData } from './vectorPathBuilder'

export function mapNodeType(rawType: string): DesignNodeType {
  if (rawType === 'FRAME' || rawType === 'COMPONENT' || rawType === 'INSTANCE' || rawType === 'SECTION') {
    return 'frame'
  }
  if (rawType === 'ELLIPSE') return 'ellipse'
  if (rawType === 'TEXT') return 'text'
  if (rawType === 'VECTOR' || rawType === 'STAR' || rawType === 'POLYGON' || rawType === 'LINE') {
    return 'path'
  }
  return 'rect'
}

function mapQueryNodeType(rawType: string): DesignQueryNodeType {
  if (rawType === 'COMPONENT' || rawType === 'COMPONENT_SET') return 'component'
  if (rawType === 'INSTANCE') return 'instance'
  return mapNodeType(rawType)
}

export function getWorldOrigin(editor: Editor, nodeId?: string): { x: number; y: number } {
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

function inferAxisSizing(
  editor: Editor,
  nodeId: string
): { widthSizing?: DesignLayoutSizing; heightSizing?: DesignLayoutSizing } {
  const node = editor.getNode(nodeId)
  if (!node) return {}
  const parent = node.parentId ? editor.getNode(node.parentId) : undefined
  const parentMode = parent?.layoutMode ?? 'NONE'

  let widthSizing: DesignLayoutSizing = 'FIXED'
  let heightSizing: DesignLayoutSizing = 'FIXED'

  if (node.type === 'TEXT') {
    if (node.textAutoResize === 'WIDTH_AND_HEIGHT') {
      widthSizing = 'HUG'
      heightSizing = 'HUG'
    } else if (node.textAutoResize === 'HEIGHT') {
      heightSizing = 'HUG'
    }
  } else if (node.layoutMode === 'HORIZONTAL') {
    if (node.primaryAxisSizing === 'HUG') widthSizing = 'HUG'
    if (node.counterAxisSizing === 'HUG') heightSizing = 'HUG'
  } else if (node.layoutMode === 'VERTICAL') {
    if (node.counterAxisSizing === 'HUG') widthSizing = 'HUG'
    if (node.primaryAxisSizing === 'HUG') heightSizing = 'HUG'
  }

  if (parentMode === 'HORIZONTAL') {
    if (node.layoutGrow > 0) widthSizing = 'FILL'
    if (node.layoutAlignSelf === 'STRETCH') heightSizing = 'FILL'
  } else if (parentMode === 'VERTICAL') {
    if (node.layoutAlignSelf === 'STRETCH') widthSizing = 'FILL'
    if (node.layoutGrow > 0) heightSizing = 'FILL'
  }

  return {
    ...(widthSizing !== 'FIXED' ? { widthSizing } : {}),
    ...(heightSizing !== 'FIXED' ? { heightSizing } : {}),
  }
}

export function readNodeReceipt(
  editor: Editor,
  nodeId: string,
  meta?: {
    action?: DesignNodeReceipt['action']
    tempId?: string
    warnings?: string[]
  }
): DesignNodeReceipt | null {
  const node = editor.getNode(nodeId)
  if (!node) return null
  const pageId = editor.state.currentPageId
  const parentId = node.parentId && node.parentId !== pageId ? node.parentId : undefined
  const parentOrigin = getWorldOrigin(editor, parentId)
  const children = editor.getChildren(node.id)
  const inferredSizing = inferAxisSizing(editor, node.id)

  const receipt: DesignNodeReceipt = {
    id: node.id,
    ...(meta?.tempId ? { tempId: meta.tempId } : {}),
    ...(meta?.action ? { action: meta.action } : {}),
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
    radius: node.cornerRadius || undefined,
    opacity: node.opacity < 0.999 ? Math.round(node.opacity * 100) / 100 : undefined,
    ...(node.clipsContent ? { clipsContent: true } : {}),
    ...inferredSizing,
  }

  if (node.type === 'TEXT') {
    receipt.text = node.text || undefined
    receipt.fontSize = node.fontSize || undefined
    if (node.fontWeight && node.fontWeight !== 400) receipt.fontWeight = node.fontWeight
    if (node.fontFamily) receipt.fontFamily = node.fontFamily
    if (node.italic) receipt.italic = true
    if (node.textAlignHorizontal && node.textAlignHorizontal !== 'LEFT') {
      receipt.textAlign = node.textAlignHorizontal
    }
    if (node.textAlignVertical && node.textAlignVertical !== 'TOP') {
      receipt.verticalAlign = node.textAlignVertical
    }
    if (node.textAutoResize && node.textAutoResize !== 'NONE') {
      receipt.textAutoResize = node.textAutoResize
    }
    if (node.lineHeight?.unit === 'PIXELS') {
      receipt.lineHeight = node.lineHeight.value
    }
    if (node.letterSpacing?.value) {
      receipt.letterSpacing = node.letterSpacing.value
    }
    if (node.maxLines) {
      receipt.maxLines = node.maxLines
    }
  }

  if (node.layoutMode && node.layoutMode !== 'NONE') {
    receipt.layoutMode = node.layoutMode
    receipt.itemSpacing = node.itemSpacing
    receipt.paddingTop = node.paddingTop
    receipt.paddingRight = node.paddingRight
    receipt.paddingBottom = node.paddingBottom
    receipt.paddingLeft = node.paddingLeft
    receipt.primaryAxisAlign = node.primaryAxisAlign
    if (node.counterAxisAlign && node.counterAxisAlign !== 'BASELINE') {
      receipt.counterAxisAlign = node.counterAxisAlign
    }
  }
  if (node.layoutPositioning === 'ABSOLUTE') {
    receipt.layoutPositioning = 'ABSOLUTE'
  }
  if (node.layoutGrow > 0) {
    receipt.layoutGrow = node.layoutGrow
  }
  if (node.layoutAlignSelf && node.layoutAlignSelf !== 'AUTO') {
    receipt.layoutAlignSelf = node.layoutAlignSelf
  }
  if (children.length > 0) {
    receipt.childIds = children.map((child) => child.id)
  }
  if (node.vectorNetwork) {
    receipt.vectorVertexCount = node.vectorNetwork.vertices.length
  }
  if (meta?.warnings && meta.warnings.length > 0) {
    receipt.warnings = meta.warnings
  }
  return receipt
}

export function toSummaryItem(receipt: DesignNodeReceipt): DesignNodeSummaryItem {
  return {
    id: receipt.id,
    ...(receipt.tempId ? { tempId: receipt.tempId } : {}),
    action: receipt.action ?? 'updated',
    name: receipt.name,
    worldX: receipt.worldX,
    worldY: receipt.worldY,
    width: receipt.width,
    height: receipt.height,
    ...(receipt.warnings && receipt.warnings.length > 0 ? { warnings: receipt.warnings } : {}),
  }
}

export function formatReceiptsByMode(
  receipts: DesignNodeReceipt[],
  mode: DesignResponseMode = 'summary'
): DesignNodeSummaryItem[] | DesignNodeReceipt[] {
  return mode === 'full' ? receipts : receipts.map(toSummaryItem)
}

/**
 * 轻量事务快照：任何节点参数报错或 dryRun=true 时完整回滚整幅 SceneGraph，
 * 保留存活节点引用身份并同步发出删除/更新事件，彻底杜绝“半截落盘”产生的幽灵节点。
 */
export function runCanvasTransaction<T>(
  editor: Editor,
  dryRun: boolean,
  onCommit: () => void,
  work: () => T
): T {
  const graph = editor.graph
  const nodeRefs = new Map(graph.nodes)
  const savedNodes = structuredClone(graph.nodes)
  const savedInstanceIndex = structuredClone(graph.instanceIndex)

  const rollback = () => {
    const liveBeforeRestore = new Map(graph.nodes)
    graph.nodes.clear()
    for (const [id, snapshot] of savedNodes) {
      const refNode = nodeRefs.get(id)
      if (refNode) {
        for (const key of Object.keys(refNode)) {
          if (!(key in snapshot)) {
            Reflect.deleteProperty(refNode, key)
          }
        }
        Object.assign(refNode, structuredClone(snapshot))
        graph.nodes.set(id, refNode)
      } else {
        graph.nodes.set(id, structuredClone(snapshot))
      }
    }

    graph.instanceIndex.clear()
    for (const [k, v] of savedInstanceIndex) {
      graph.instanceIndex.set(k, v)
    }

    graph.connectorIds.clear()
    for (const node of graph.nodes.values()) {
      if (node.type === 'CONNECTOR') graph.connectorIds.add(node.id)
    }

    graph.clearAbsPosCache()
    for (const [id, node] of liveBeforeRestore) {
      if (!graph.nodes.has(id)) {
        graph.emitter.emit('node:deleted', id, node.parentId)
      }
    }
    for (const [id, node] of graph.nodes) {
      if (liveBeforeRestore.has(id)) {
        graph.emitter.emit('node:updated', id, node)
      } else {
        graph.emitter.emit('node:created', node)
      }
    }
    editor.requestRender()
  }

  try {
    const result = work()
    if (dryRun) {
      rollback()
    } else {
      editor.requestRender()
      onCommit()
    }
    return result
  } catch (error) {
    rollback()
    throw error
  }
}

function buildSizingPatch(
  editor: Editor,
  nodeId: string,
  resolvedParentId: string | undefined,
  patch: Pick<
    DesignNodePatchInput,
    | 'layoutMode'
    | 'widthSizing'
    | 'heightSizing'
    | 'textAutoResize'
    | 'layoutGrow'
    | 'layoutAlignSelf'
  >
): Record<string, unknown> {
  const existing = editor.getNode(nodeId)
  if (!existing) return {}
  const updates: Record<string, unknown> = {}

  const effectiveLayoutMode =
    patch.layoutMode === null
      ? 'NONE'
      : (patch.layoutMode ?? existing.layoutMode)
  const parent = resolvedParentId ? editor.getNode(resolvedParentId) : undefined
  const parentMode = parent?.layoutMode ?? 'NONE'

  const wSizing = patch.widthSizing
  const hSizing = patch.heightSizing

  // 1. Auto Layout 容器自身的 HUG / FIXED 尺寸策略
  if (effectiveLayoutMode === 'HORIZONTAL') {
    if (wSizing === 'HUG' || wSizing === 'FIXED') updates.primaryAxisSizing = wSizing
    else if (patch.layoutMode && existing.layoutMode === 'NONE' && wSizing === undefined) {
      updates.primaryAxisSizing = 'FIXED'
    }
    if (hSizing === 'HUG' || hSizing === 'FIXED') updates.counterAxisSizing = hSizing
    else if (patch.layoutMode && existing.layoutMode === 'NONE' && hSizing === undefined) {
      updates.counterAxisSizing = 'FIXED'
    }
  } else if (effectiveLayoutMode === 'VERTICAL') {
    if (hSizing === 'HUG' || hSizing === 'FIXED') updates.primaryAxisSizing = hSizing
    else if (patch.layoutMode && existing.layoutMode === 'NONE' && hSizing === undefined) {
      updates.primaryAxisSizing = 'FIXED'
    }
    if (wSizing === 'HUG' || wSizing === 'FIXED') updates.counterAxisSizing = wSizing
    else if (patch.layoutMode && existing.layoutMode === 'NONE' && wSizing === undefined) {
      updates.counterAxisSizing = 'FIXED'
    }
  }

  // 2. 文本节点的自适应宽高（避免手量文本宽度）
  if (existing.type === 'TEXT') {
    if (patch.textAutoResize !== undefined) {
      updates.textAutoResize = patch.textAutoResize
    } else if (wSizing !== undefined || hSizing !== undefined) {
      const nextW = wSizing ?? (existing.textAutoResize === 'WIDTH_AND_HEIGHT' ? 'HUG' : 'FIXED')
      const nextH =
        hSizing ??
        (existing.textAutoResize === 'WIDTH_AND_HEIGHT' || existing.textAutoResize === 'HEIGHT'
          ? 'HUG'
          : 'FIXED')
      if (nextW === 'HUG' && nextH === 'HUG') {
        updates.textAutoResize = 'WIDTH_AND_HEIGHT'
      } else if (nextH === 'HUG') {
        updates.textAutoResize = 'HEIGHT'
      } else {
        updates.textAutoResize = 'NONE'
      }
    }
  }

  // 3. 作为 Auto Layout 子项时的 FILL 弹性拉伸映射
  if (parentMode === 'HORIZONTAL') {
    if (wSizing === 'FILL') updates.layoutGrow = 1
    else if (wSizing === 'FIXED' || wSizing === 'HUG') updates.layoutGrow = 0
    if (hSizing === 'FILL') updates.layoutAlignSelf = 'STRETCH'
    else if (hSizing === 'FIXED' || hSizing === 'HUG') updates.layoutAlignSelf = 'AUTO'
  } else if (parentMode === 'VERTICAL') {
    if (wSizing === 'FILL') updates.layoutAlignSelf = 'STRETCH'
    else if (wSizing === 'FIXED' || wSizing === 'HUG') updates.layoutAlignSelf = 'AUTO'
    if (hSizing === 'FILL') updates.layoutGrow = 1
    else if (hSizing === 'FIXED' || hSizing === 'HUG') updates.layoutGrow = 0
  }

  // 显式传入的 layoutGrow / layoutAlignSelf 优先级最高
  if (patch.layoutGrow !== undefined) updates.layoutGrow = patch.layoutGrow
  if (patch.layoutAlignSelf !== undefined) updates.layoutAlignSelf = patch.layoutAlignSelf

  return updates
}

function applyPatchToExistingNode(
  editor: Editor,
  nodeId: string,
  item: DesignNodePatchInput,
  resolvedParentId: string | undefined,
  warnings: string[]
): void {
  const existing = editor.getNode(nodeId)
  if (!existing) throw new Error(`node_not_found: 节点 "${nodeId}" 不存在`)

  const updates: Record<string, unknown> = {}

  if (item.name !== undefined) updates.name = item.name

  // 仅在显式提供 x 或 y 时更新坐标，彻底消除 PATCH 时误改位置
  if (item.x !== undefined || item.y !== undefined) {
    const coordSpace = item.coordinateSpace ?? 'local'
    const parentOrigin =
      coordSpace === 'absolute' && resolvedParentId
        ? getWorldOrigin(editor, resolvedParentId)
        : { x: 0, y: 0 }
    if (item.x !== undefined) updates.x = item.x - parentOrigin.x
    if (item.y !== undefined) updates.y = item.y - parentOrigin.y

    if (resolvedParentId) {
      const parentNode = editor.getNode(resolvedParentId)
      const effectivePos = item.layoutPositioning ?? existing.layoutPositioning
      if (
        parentNode &&
        parentNode.layoutMode !== 'NONE' &&
        effectivePos !== 'ABSOLUTE' &&
        ((item.x ?? 0) !== 0 || (item.y ?? 0) !== 0)
      ) {
        warnings.push(
          `Parent "${parentNode.name}" uses Auto Layout (${parentNode.layoutMode}); manual x/y was reflowed. Pass layoutPositioning="ABSOLUTE" to pin manually.`
        )
      }
    }
  }

  if (item.width !== undefined) updates.width = item.width
  if (item.height !== undefined) updates.height = item.height

  // Fill: undefined 保持原值；null / "none" / "transparent" 清空
  if (item.fill !== undefined) {
    if (item.fill === null) {
      updates.fills = []
    } else {
      const trimmed = item.fill.trim().toLowerCase()
      if (trimmed === 'none' || trimmed === 'transparent') {
        updates.fills = []
      } else {
        const color = resolveColorInput(item.fill)
        if (color) {
          updates.fills = [{ type: 'SOLID', color, opacity: 1, visible: true }]
        } else {
          warnings.push(`Unrecognized fill color "${item.fill}"; fill was not updated.`)
        }
      }
    }
  }

  // Stroke: undefined 保持原值；null / "none" / "transparent" 清空；只改 strokeWidth/strokeAlign 也可独立生效
  if (item.stroke !== undefined) {
    if (item.stroke === null) {
      updates.strokes = []
    } else {
      const trimmed = item.stroke.trim().toLowerCase()
      if (trimmed === 'none' || trimmed === 'transparent') {
        updates.strokes = []
      } else {
        const color = resolveColorInput(item.stroke)
        if (color) {
          const prevStroke = existing.strokes[0]
          updates.strokes = [
            {
              type: 'SOLID',
              color,
              weight: item.strokeWidth ?? prevStroke?.weight ?? 1,
              opacity: 1,
              visible: true,
              align: item.strokeAlign ?? prevStroke?.align ?? 'INSIDE',
            },
          ]
        } else {
          warnings.push(`Unrecognized stroke color "${item.stroke}"; stroke was not updated.`)
        }
      }
    }
  } else if (item.strokeWidth !== undefined || item.strokeAlign !== undefined) {
    if (item.strokeWidth === null || item.strokeWidth === 0) {
      updates.strokes = []
    } else if (existing.strokes[0]) {
      updates.strokes = [
        {
          ...existing.strokes[0],
          ...(item.strokeWidth !== undefined ? { weight: item.strokeWidth } : {}),
          ...(item.strokeAlign !== undefined ? { align: item.strokeAlign } : {}),
        },
      ]
    }
  }

  if (item.radius !== undefined) updates.cornerRadius = item.radius ?? 0
  if (item.opacity !== undefined) updates.opacity = item.opacity ?? 1
  if (item.clipsContent !== undefined) updates.clipsContent = item.clipsContent

  // 原生文本排版原语
  if (item.text !== undefined) updates.text = item.text ?? ''
  if (item.fontSize !== undefined) updates.fontSize = item.fontSize
  if (item.fontWeight !== undefined) updates.fontWeight = item.fontWeight
  if (item.fontFamily !== undefined) updates.fontFamily = item.fontFamily
  if (item.italic !== undefined) updates.italic = item.italic
  if (item.textAlign !== undefined) updates.textAlignHorizontal = item.textAlign
  if (item.verticalAlign !== undefined) updates.textAlignVertical = item.verticalAlign
  if (item.lineHeight !== undefined) {
    updates.lineHeight =
      item.lineHeight === null ? null : { value: item.lineHeight, unit: 'PIXELS' }
  }
  if (item.letterSpacing !== undefined) {
    updates.letterSpacing = { value: item.letterSpacing ?? 0, unit: 'PIXELS' }
  }
  if (item.maxLines !== undefined) {
    updates.maxLines = item.maxLines
  }

  // Auto Layout 容器与约束字段
  if (item.layoutMode !== undefined) {
    const nextMode = item.layoutMode ?? 'NONE'
    if (
      nextMode !== 'NONE' &&
      existing.layoutMode === 'NONE' &&
      editor.getChildren(existing.id).length > 0
    ) {
      warnings.push(
        `Enabled Auto Layout (${nextMode}) on "${existing.name}" which already has ${editor.getChildren(existing.id).length} children; children were reflowed.`
      )
    }
    updates.layoutMode = nextMode
  }
  if (item.layoutPositioning !== undefined) updates.layoutPositioning = item.layoutPositioning
  if (item.itemSpacing !== undefined) updates.itemSpacing = item.itemSpacing ?? 0
  if (item.padding !== undefined) {
    const base = item.padding ?? 0
    updates.paddingTop = item.paddingTop ?? base
    updates.paddingRight = item.paddingRight ?? base
    updates.paddingBottom = item.paddingBottom ?? base
    updates.paddingLeft = item.paddingLeft ?? base
  } else {
    if (item.paddingTop !== undefined) updates.paddingTop = item.paddingTop ?? 0
    if (item.paddingRight !== undefined) updates.paddingRight = item.paddingRight ?? 0
    if (item.paddingBottom !== undefined) updates.paddingBottom = item.paddingBottom ?? 0
    if (item.paddingLeft !== undefined) updates.paddingLeft = item.paddingLeft ?? 0
  }
  if (item.primaryAxisAlign !== undefined) updates.primaryAxisAlign = item.primaryAxisAlign
  if (item.counterAxisAlign !== undefined) updates.counterAxisAlign = item.counterAxisAlign
  if (item.horizontalConstraint !== undefined) {
    updates.horizontalConstraint = item.horizontalConstraint
  }
  if (item.verticalConstraint !== undefined) {
    updates.verticalConstraint = item.verticalConstraint
  }

  Object.assign(updates, buildSizingPatch(editor, nodeId, resolvedParentId, item))
  editor.updateNode(nodeId, updates)

  if (item.pathData !== undefined) {
    updateVectorNodePathData(
      editor,
      nodeId,
      item.width ?? existing.width,
      item.height ?? existing.height,
      item.pathData,
      {
        fill: item.fill === null ? 'none' : item.fill,
        stroke: item.stroke === null ? 'none' : item.stroke,
        strokeWidth: item.strokeWidth ?? undefined,
        strokeAlign: item.strokeAlign,
        viewBox: item.viewBox,
      }
    )
  }
}

function createSingleNode(
  editor: Editor,
  item: DesignNodeCreateInput,
  batchIdAliases: Map<string, string>,
  warnings: string[]
): { id: string; tempId?: string } {
  const aliasKey = item.tempId ?? item.id
  const mappedParentId = item.parentId
    ? (batchIdAliases.get(item.parentId) ?? item.parentId)
    : undefined

  if (mappedParentId && !editor.getNode(mappedParentId)) {
    throw new Error(
      `parent_not_found: 节点 "${item.name ?? aliasKey ?? item.type}" 指定的 parentId "${item.parentId}" 不存在。`
    )
  }

  const rawX = item.x ?? 0
  const rawY = item.y ?? 0
  const width = item.width ?? (item.type === 'text' ? 120 : 100)
  const height = item.height ?? (item.type === 'text' ? Math.ceil((item.fontSize ?? 14) * 1.45) : 40)

  const coordSpace = item.coordinateSpace ?? 'local'
  const parentOrigin =
    coordSpace === 'absolute' && mappedParentId
      ? getWorldOrigin(editor, mappedParentId)
      : { x: 0, y: 0 }
  const localX = rawX - parentOrigin.x
  const localY = rawY - parentOrigin.y

  let createdId: string
  if (item.type === 'path' && item.pathData) {
    createdId = createVectorNodeFromPathData(editor, {
      x: localX,
      y: localY,
      width,
      height,
      parentId: mappedParentId,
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
    applyPatchToExistingNode(
      editor,
      createdId,
      {
        id: createdId,
        layoutPositioning: item.layoutPositioning,
        layoutGrow: item.layoutGrow,
        layoutAlignSelf: item.layoutAlignSelf,
        widthSizing: item.widthSizing,
        heightSizing: item.heightSizing,
        horizontalConstraint: item.horizontalConstraint,
        verticalConstraint: item.verticalConstraint,
      },
      mappedParentId,
      warnings
    )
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
    createdId = editor.createShape(
      shapeType,
      localX,
      localY,
      width,
      height,
      mappedParentId,
      item.name
    )
    // TEXT 默认开启 WIDTH_AND_HEIGHT（除非显式指定了固定 width 或 textAutoResize），避免新建短文案莫名折行
    const defaultTextAutoResize =
      item.type === 'text' &&
      item.textAutoResize === undefined &&
      item.width === undefined &&
      item.widthSizing === undefined
        ? 'WIDTH_AND_HEIGHT'
        : item.textAutoResize

    applyPatchToExistingNode(
      editor,
      createdId,
      {
        ...item,
        id: createdId,
        x: rawX,
        y: rawY,
        width,
        height,
        textAutoResize: defaultTextAutoResize,
        pathData: undefined,
      },
      mappedParentId,
      warnings
    )
  }

  if (aliasKey) {
    batchIdAliases.set(aliasKey, createdId)
  }
  return { id: createdId, tempId: aliasKey }
}

export function createNodesBatch(
  editor: Editor,
  incoming: DesignNodeCreateInput[],
  options: DesignMutationOptions,
  onCommit: () => void
): DesignMutationBatchResult {
  const dryRun = options.dryRun === true
  const responseMode = options.responseMode ?? 'summary'

  return runCanvasTransaction(editor, dryRun, onCommit, () => {
    const batchIdAliases = new Map<string, string>()
    const idMap: Record<string, string> = {}
    const touched: Array<{ id: string; tempId?: string; warnings: string[] }> = []

    for (const item of incoming) {
      const warnings: string[] = []
      const created = createSingleNode(editor, item, batchIdAliases, warnings)
      if (created.tempId) {
        idMap[created.tempId] = created.id
      }
      touched.push({ id: created.id, tempId: created.tempId, warnings })
    }

    editor.layOutStaleCurrentPage()
    const allWarnings: string[] = []
    const receipts: DesignNodeReceipt[] = []
    for (const entry of touched) {
      allWarnings.push(...entry.warnings)
      const receipt = readNodeReceipt(editor, entry.id, {
        action: 'created',
        tempId: entry.tempId,
        warnings: entry.warnings,
      })
      if (receipt) receipts.push(receipt)
    }

    return {
      dryRun,
      createdCount: receipts.length,
      updatedCount: 0,
      ...(Object.keys(idMap).length > 0 ? { idMap } : {}),
      warnings: allWarnings,
      nodes: formatReceiptsByMode(receipts, responseMode),
    }
  })
}

export function updateNodesBatch(
  editor: Editor,
  incoming: DesignNodePatchInput[],
  options: DesignMutationOptions,
  onCommit: () => void
): DesignMutationBatchResult {
  const dryRun = options.dryRun === true
  const responseMode = options.responseMode ?? 'summary'

  return runCanvasTransaction(editor, dryRun, onCommit, () => {
    const pageId = editor.state.currentPageId
    const touched: Array<{ id: string; warnings: string[] }> = []

    for (const item of incoming) {
      const existing = editor.getNode(item.id)
      if (!existing) {
        throw new Error(
          `node_not_found: 节点 "${item.id}" 不存在。创建节点时的临时 id 不会落盘，请使用回执返回的真实 id 或调用 pencil_query_nodes 查询。`
        )
      }

      const warnings: string[] = []
      let resolvedParentId =
        existing.parentId && existing.parentId !== pageId ? existing.parentId : undefined

      if (item.parentId !== undefined) {
        const targetParent = item.parentId === null ? pageId : item.parentId
        if (targetParent !== pageId && !editor.getNode(targetParent)) {
          throw new Error(`parent_not_found: 目标父容器 "${targetParent}" 不存在。`)
        }
        if (existing.parentId !== targetParent && targetParent !== existing.id) {
          editor.reparentNodes([existing.id], targetParent)
        }
        resolvedParentId = targetParent === pageId ? undefined : targetParent
      }

      applyPatchToExistingNode(editor, existing.id, item, resolvedParentId, warnings)
      touched.push({ id: existing.id, warnings })
    }

    editor.layOutStaleCurrentPage()
    const allWarnings: string[] = []
    const receipts: DesignNodeReceipt[] = []
    for (const entry of touched) {
      allWarnings.push(...entry.warnings)
      const receipt = readNodeReceipt(editor, entry.id, {
        action: 'updated',
        warnings: entry.warnings,
      })
      if (receipt) receipts.push(receipt)
    }

    return {
      dryRun,
      createdCount: 0,
      updatedCount: receipts.length,
      warnings: allWarnings,
      nodes: formatReceiptsByMode(receipts, responseMode),
    }
  })
}

export function upsertNodesBatch(
  editor: Editor,
  incoming: DesignNodeUpsertInput[],
  options: DesignMutationOptions,
  onCommit: () => void
): DesignMutationBatchResult {
  const dryRun = options.dryRun === true
  const responseMode = options.responseMode ?? 'summary'

  return runCanvasTransaction(editor, dryRun, onCommit, () => {
    const pageId = editor.state.currentPageId
    const batchIdAliases = new Map<string, string>()
    const idMap: Record<string, string> = {}
    const touched: Array<{
      id: string
      tempId?: string
      action: 'created' | 'updated'
      warnings: string[]
    }> = []
    let createdCount = 0
    let updatedCount = 0

    for (const item of incoming) {
      const warnings: string[] = []
      const resolvedExistingId = item.id ? (batchIdAliases.get(item.id) ?? item.id) : undefined
      const existing = resolvedExistingId ? editor.getNode(resolvedExistingId) : undefined

      if (existing) {
        let resolvedParentId =
          existing.parentId && existing.parentId !== pageId ? existing.parentId : undefined
        if (item.parentId !== undefined) {
          const mappedParent =
            item.parentId === null
              ? pageId
              : (batchIdAliases.get(item.parentId) ?? item.parentId)
          if (mappedParent !== pageId && !editor.getNode(mappedParent)) {
            throw new Error(`parent_not_found: 节点 "${existing.name}" 指定的 parentId "${item.parentId}" 不存在。`)
          }
          if (existing.parentId !== mappedParent && mappedParent !== existing.id) {
            editor.reparentNodes([existing.id], mappedParent)
          }
          resolvedParentId = mappedParent === pageId ? undefined : mappedParent
        }
        applyPatchToExistingNode(
          editor,
          existing.id,
          { ...item, id: existing.id },
          resolvedParentId,
          warnings
        )
        updatedCount += 1
        touched.push({ id: existing.id, action: 'updated', warnings })
      } else {
        if (!item.type) {
          throw new Error(
            `node_not_found: 节点 "${item.id ?? item.name ?? 'unknown'}" 不存在，且未提供创建所需的 type 字段（若想局部更新已有节点，请核对真实节点 id）。`
          )
        }
        const created = createSingleNode(
          editor,
          {
            ...(item as DesignNodeCreateInput),
            type: item.type,
            tempId: item.tempId ?? item.id,
          },
          batchIdAliases,
          warnings
        )
        if (created.tempId) {
          idMap[created.tempId] = created.id
        }
        createdCount += 1
        touched.push({ id: created.id, tempId: created.tempId, action: 'created', warnings })
      }
    }

    editor.layOutStaleCurrentPage()
    const allWarnings: string[] = []
    const receipts: DesignNodeReceipt[] = []
    for (const entry of touched) {
      allWarnings.push(...entry.warnings)
      const receipt = readNodeReceipt(editor, entry.id, {
        action: entry.action,
        tempId: entry.tempId,
        warnings: entry.warnings,
      })
      if (receipt) receipts.push(receipt)
    }

    return {
      dryRun,
      createdCount,
      updatedCount,
      ...(Object.keys(idMap).length > 0 ? { idMap } : {}),
      warnings: allWarnings,
      nodes: formatReceiptsByMode(receipts, responseMode),
    }
  })
}

export function reparentNodesBatch(
  editor: Editor,
  moves: ReparentMoveInput[],
  options: DesignMutationOptions,
  onCommit: () => void
): DesignMutationBatchResult {
  const dryRun = options.dryRun === true
  const responseMode = options.responseMode ?? 'summary'

  return runCanvasTransaction(editor, dryRun, onCommit, () => {
    const pageId = editor.state.currentPageId
    const touchedIds: string[] = []

    for (const move of moves) {
      const node = editor.getNode(move.id)
      if (!node) {
        throw new Error(`node_not_found: 节点 "${move.id}" 不存在，无法调整父级。`)
      }
      const targetParentId = move.parentId ? move.parentId : pageId
      const targetParent = editor.getNode(targetParentId)
      if (!targetParent) {
        throw new Error(`parent_not_found: 目标父容器 "${targetParentId}" 不存在。`)
      }
      if (move.id === targetParentId || editor.graph.isDescendant(targetParentId, move.id)) {
        throw new Error(`invalid_hierarchy: 不能将节点 "${node.name}" 移入其自身或后代内部。`)
      }

      const oldWorldOrigin = getWorldOrigin(
        editor,
        node.parentId && node.parentId !== pageId ? node.parentId : undefined
      )
      const worldX = oldWorldOrigin.x + node.x
      const worldY = oldWorldOrigin.y + node.y

      if (node.parentId !== targetParentId) {
        editor.reparentNodes([node.id], targetParentId)
      }

      if (move.preserveWorldPosition !== false) {
        const newWorldOrigin = getWorldOrigin(
          editor,
          targetParentId !== pageId ? targetParentId : undefined
        )
        editor.updateNode(node.id, {
          x: worldX - newWorldOrigin.x,
          y: worldY - newWorldOrigin.y,
        })
      }

      if (move.index !== undefined) {
        const parentRef = editor.graph.getNode(targetParentId)
        if (parentRef) {
          const filtered = parentRef.childIds.filter((cid) => cid !== node.id)
          const clamped = Math.max(0, Math.min(filtered.length, Math.floor(move.index)))
          filtered.splice(clamped, 0, node.id)
          parentRef.childIds = filtered
        }
      }

      touchedIds.push(node.id)
    }

    editor.layOutStaleCurrentPage()
    const receipts: DesignNodeReceipt[] = []
    for (const id of touchedIds) {
      const receipt = readNodeReceipt(editor, id, { action: 'reparented' })
      if (receipt) receipts.push(receipt)
    }

    return {
      dryRun,
      createdCount: 0,
      updatedCount: receipts.length,
      warnings: [],
      nodes: formatReceiptsByMode(receipts, responseMode),
    }
  })
}

function matchesAnyNameFilter(name: string, patterns: string[]): boolean {
  const lower = name.trim().toLowerCase()
  return patterns.some((pattern) => {
    const p = pattern.trim().toLowerCase()
    if (!p) return false
    if (p.includes('*')) {
      const escaped = p.replace(/[.+?^${}()|[\]\\]/g, '\\$&').replaceAll('*', '.*')
      return new RegExp(`^${escaped}$`, 'i').test(name.trim())
    }
    return lower === p || lower.includes(p)
  })
}

function pruneClonedSubtree(
  editor: Editor,
  rootId: string,
  keepNames?: string[],
  excludeNames?: string[]
): number {
  let pruned = 0

  if (keepNames && keepNames.length > 0) {
    for (const child of editor.getChildren(rootId)) {
      if (!matchesAnyNameFilter(child.name, keepNames)) {
        pruned += 1 + editor.graph.countDescendants(child.id)
        editor.graph.deleteNode(child.id)
      }
    }
  }

  if (excludeNames && excludeNames.length > 0) {
    const walk = (parentId: string) => {
      for (const child of editor.getChildren(parentId)) {
        if (matchesAnyNameFilter(child.name, excludeNames)) {
          pruned += 1 + editor.graph.countDescendants(child.id)
          editor.graph.deleteNode(child.id)
        } else {
          walk(child.id)
        }
      }
    }
    walk(rootId)
  }

  return pruned
}

export function duplicateNodeSelective(
  editor: Editor,
  nodeId: string,
  offsetX: number,
  offsetY: number,
  options: DuplicateNodeOptions,
  onCommit: () => void
): DuplicateNodeResult {
  const dryRun = options.dryRun === true
  const responseMode = options.responseMode ?? 'summary'

  return runCanvasTransaction(editor, dryRun, onCommit, () => {
    const source = editor.getNode(nodeId)
    if (!source) {
      throw new Error(`node_not_found: 节点 "${nodeId}" 不存在，无法克隆。`)
    }
    if (options.parentId && !editor.getNode(options.parentId)) {
      throw new Error(`parent_not_found: 目标父容器 "${options.parentId}" 不存在。`)
    }

    const targetParentId = options.parentId ?? source.parentId ?? editor.state.currentPageId
    const count = Math.max(1, Math.min(20, Math.floor(options.count ?? 1)))
    const createdIds: string[] = []
    let prunedCount = 0

    for (let i = 1; i <= count; i += 1) {
      const clone = editor.duplicateNode(source, targetParentId, {
        x: source.x + offsetX * i,
        y: source.y + offsetY * i,
      })
      if (clone) {
        if (options.newName?.trim()) {
          const label = count > 1 ? `${options.newName.trim()} ${i}` : options.newName.trim()
          editor.renameNode(clone.id, label)
        }
        prunedCount += pruneClonedSubtree(
          editor,
          clone.id,
          options.keepNames,
          options.excludeNames
        )
        createdIds.push(clone.id)
      }
    }

    editor.layOutStaleCurrentPage()
    const receipts: DesignNodeReceipt[] = []
    for (const id of createdIds) {
      const receipt = readNodeReceipt(editor, id, { action: 'cloned' })
      if (receipt) receipts.push(receipt)
    }

    return {
      dryRun,
      createdCount: receipts.length,
      prunedCount,
      nodes: formatReceiptsByMode(receipts, responseMode),
    }
  })
}

const DEFAULT_QUERY_FIELDS = [
  'id',
  'parentId',
  'type',
  'name',
  'x',
  'y',
  'width',
  'height',
  'text',
] as const

function compilePattern(pattern?: string): ((text: string) => boolean) | null {
  const trimmed = pattern?.trim()
  if (!trimmed) return null
  try {
    const regex = new RegExp(trimmed, 'i')
    return (text: string) => regex.test(text)
  } catch {
    const lower = trimmed.toLowerCase()
    return (text: string) => text.toLowerCase().includes(lower)
  }
}

export function queryCanvasNodes(
  editor: Editor,
  options: QueryNodesOptions = {}
): QueryNodesResult {
  editor.layOutStaleCurrentPage()
  const filter = options.filter ?? {}
  const limit = Math.max(1, Math.min(500, Math.floor(options.limit ?? 100)))
  const fields =
    options.fields && options.fields.length > 0 ? options.fields : [...DEFAULT_QUERY_FIELDS]

  if (filter.ancestorId && !editor.getNode(filter.ancestorId)) {
    throw new Error(`node_not_found: ancestorId "${filter.ancestorId}" 不存在。`)
  }

  const allowedTypes = filter.types && filter.types.length > 0 ? new Set(filter.types) : null
  const nameMatcher = compilePattern(filter.namePattern)
  const textMatcher = compilePattern(filter.textPattern)

  const layers = editor.getLayerTree()
  const matchedIds: string[] = []

  for (const { node } of layers) {
    if (filter.ancestorId && !editor.graph.isDescendant(node.id, filter.ancestorId)) {
      continue
    }
    const queryType = mapQueryNodeType(node.type)
    if (allowedTypes && !allowedTypes.has(queryType)) {
      continue
    }
    if (nameMatcher && !nameMatcher(node.name || '')) {
      continue
    }
    if (textMatcher && !textMatcher(node.text || '')) {
      continue
    }
    matchedIds.push(node.id)
  }

  const sliced = matchedIds.slice(0, limit)
  const projected: Array<Record<string, unknown>> = []

  for (const id of sliced) {
    const receipt = readNodeReceipt(editor, id)
    if (!receipt) continue
    const rawNode = editor.getNode(id)
    const row: Record<string, unknown> = {}
    for (const field of fields) {
      if (field === 'rawType') {
        row.rawType = rawNode?.type
      } else if (field in receipt) {
        const val = (receipt as unknown as Record<string, unknown>)[field]
        if (val !== undefined) row[field] = val
      }
    }
    if (!('id' in row)) row.id = receipt.id
    projected.push(row)
  }

  return {
    totalMatched: matchedIds.length,
    returnedCount: projected.length,
    truncated: matchedIds.length > sliced.length,
    nodes: projected,
  }
}
