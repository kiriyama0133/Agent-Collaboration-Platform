import type { Editor } from '@open-pencil/core'
import type {
  LayoutAuditIssueDto,
  LayoutAuditOptions,
  LayoutAuditReportDto,
  TextMeasurementInput,
  TextMeasurementResult,
} from '../types/canvas'

interface Box {
  x: number
  y: number
  w: number
  h: number
}

function overlapArea(a: Box, b: Box): number {
  const x = Math.max(0, Math.min(a.x + a.w, b.x + b.w) - Math.max(a.x, b.x))
  const y = Math.max(0, Math.min(a.y + a.h, b.y + b.h) - Math.max(a.y, b.y))
  return x * y
}

function containsCenter(outer: Box, inner: Box): boolean {
  const cx = inner.x + inner.w / 2
  const cy = inner.y + inner.h / 2
  return cx >= outer.x && cx <= outer.x + outer.w && cy >= outer.y && cy <= outer.y + outer.h
}

function isBoxInside(outer: Box, inner: Box, tolerance = 4): boolean {
  return (
    inner.x >= outer.x - tolerance &&
    inner.y >= outer.y - tolerance &&
    inner.x + inner.w <= outer.x + outer.w + tolerance &&
    inner.y + inner.h <= outer.y + outer.h + tolerance
  )
}

/**
 * 判断两个同级节点是否属于合法的视觉叠加：
 * 1. 文字/图标叠在矩形/圆底板上（如按钮、徽章）；
 * 2. 矢量路径（VECTOR/LINE/STAR/POLYGON）在图表/插画容器内的多层曲线、面积图、参考线与数据点叠加。
 */
function isIntentionalOverlay(
  a: { type: string; x: number; y: number; width: number; height: number },
  b: { type: string; x: number; y: number; width: number; height: number }
): boolean {
  const vectorTypes = new Set(['VECTOR', 'LINE'])
  if (vectorTypes.has(a.type) || vectorTypes.has(b.type)) {
    return true
  }

  const shapeTypes = new Set(['RECTANGLE', 'ROUNDED_RECTANGLE', 'ELLIPSE'])
  const labelTypes = new Set(['TEXT', 'VECTOR', 'STAR', 'POLYGON'])
  const boxA: Box = { x: a.x, y: a.y, w: a.width, h: a.height }
  const boxB: Box = { x: b.x, y: b.y, w: b.width, h: b.height }

  if (shapeTypes.has(a.type) && labelTypes.has(b.type) && isBoxInside(boxA, boxB)) {
    return true
  }
  if (shapeTypes.has(b.type) && labelTypes.has(a.type) && isBoxInside(boxB, boxA)) {
    return true
  }
  return false
}

let measureCtx: CanvasRenderingContext2D | null | undefined

function getMeasureContext(): CanvasRenderingContext2D | null {
  if (measureCtx !== undefined) return measureCtx
  if (typeof document === 'undefined') {
    measureCtx = null
    return null
  }
  const canvas = document.createElement('canvas')
  measureCtx = canvas.getContext('2d')
  return measureCtx
}

/**
 * 文本精确度量：基于 Canvas 2D 字体测量计算字重/行高/折行后的像素宽高。
 */
export function measureTextMetrics(
  text: string,
  fontSize: number,
  maxWidth?: number,
  fontWeight = 400,
  customLineHeight?: number
): TextMeasurementResult {
  const safeFontSize = Math.max(8, fontSize || 14)
  const safeWeight = Math.min(900, Math.max(100, Math.round(fontWeight || 400)))
  const lineHeight =
    customLineHeight && customLineHeight > 0
      ? Math.ceil(customLineHeight)
      : Math.ceil(safeFontSize * 1.4)
  const ctx = getMeasureContext()
  if (ctx) {
    ctx.font = `${safeWeight} ${safeFontSize}px Inter, system-ui, -apple-system, sans-serif`
  }

  const widthOf = (segment: string): number => {
    if (ctx) return ctx.measureText(segment).width
    const weightBoost = safeWeight >= 600 ? 1.05 : 1
    let width = 0
    for (const ch of segment) {
      width += (ch.charCodeAt(0) > 255 ? safeFontSize : safeFontSize * 0.58) * weightBoost
    }
    return width
  }

  const paragraphs = (text || '').split('\n')
  let totalLines = 0
  let widest = 0

  for (const paragraph of paragraphs) {
    if (!paragraph) {
      totalLines += 1
      continue
    }

    const fullWidth = widthOf(paragraph)
    if (!maxWidth || maxWidth <= 0 || fullWidth <= maxWidth) {
      totalLines += 1
      widest = Math.max(widest, fullWidth)
      continue
    }

    let currentLine = ''
    for (const ch of paragraph) {
      const next = currentLine + ch
      if (currentLine && widthOf(next) > maxWidth) {
        widest = Math.max(widest, widthOf(currentLine))
        totalLines += 1
        currentLine = ch.trim() ? ch : ''
      } else {
        currentLine = next
      }
    }
    if (currentLine) {
      widest = Math.max(widest, widthOf(currentLine))
      totalLines += 1
    }
  }

  const lineCount = Math.max(1, totalLines)
  return {
    width: Math.ceil(widest + 2),
    height: lineCount * lineHeight,
    lineCount,
    fontSize: safeFontSize,
  }
}

export function measureBatchTextMetrics(items: TextMeasurementInput[]): TextMeasurementResult[] {
  return items.map((item) => {
    const measured = measureTextMetrics(
      item.text,
      item.fontSize,
      item.maxWidth,
      item.fontWeight,
      item.lineHeight
    )
    if (item.key !== undefined) measured.key = item.key
    return measured
  })
}

/**
 * 布局体检器：自动豁免图表矢量曲线叠加与合法底板标签，支持 ignoreNodeIds 过滤并返回修复建议。
 */
export function auditCurrentPageLayout(
  editor: Editor,
  options: LayoutAuditOptions = {}
): LayoutAuditReportDto {
  editor.layOutStaleCurrentPage()
  const pageId = editor.state.currentPageId
  const layers = editor.getLayerTree()
  const ignoredSet = new Set(options.ignoreNodeIds ?? [])
  const issues: LayoutAuditIssueDto[] = []

  const topFrames = editor
    .getChildren(pageId)
    .filter((node) => node.type === 'FRAME' && node.visible)

  for (const { node } of layers) {
    if (!node.visible || ignoredSet.has(node.id)) continue

    // 1. 精确文本溢出检测（按实际字宽测量，不再误判单个窄数字如 "0"）
    if (node.type === 'TEXT' && node.text && node.textAutoResize !== 'WIDTH_AND_HEIGHT') {
      const customLh =
        node.lineHeight?.unit === 'PIXELS'
          ? node.lineHeight.value
          : node.lineHeight?.unit === 'PERCENT'
            ? ((node.fontSize || 14) * node.lineHeight.value) / 100
            : undefined
      const unwrapped = measureTextMetrics(
        node.text,
        node.fontSize || 14,
        undefined,
        node.fontWeight || 400,
        customLh
      )
      const wrapped = measureTextMetrics(
        node.text,
        node.fontSize || 14,
        Math.max(node.width, 1),
        node.fontWeight || 400,
        customLh
      )
      const singleLineForcedWrap =
        !node.text.includes('\n') &&
        wrapped.lineCount > 1 &&
        node.height < (customLh ?? Math.ceil((node.fontSize || 14) * 1.4)) * 1.75
      const heightOverflow =
        node.textAutoResize === 'NONE' && wrapped.height > node.height + 6

      if (singleLineForcedWrap || heightOverflow || node.width < Math.min(unwrapped.width, 8)) {
        issues.push({
          code: 'text-likely-overflow',
          severity: 'warning',
          nodeId: node.id,
          nodeName: node.name,
          message: `Text "${node.text.slice(0, 24)}" may wrap/overflow its ${Math.round(node.width)}x${Math.round(node.height)} box (single-line ~${unwrapped.width}px, wrapped ~${wrapped.width}x${wrapped.height}px, ${wrapped.lineCount} lines).`,
          suggestion: `Call pencil_update_nodes with { id: "${node.id}", width: ${Math.max(Math.ceil(node.width), unwrapped.width + 4)}, height: ${Math.max(Math.ceil(node.height), unwrapped.height)} } or set widthSizing="HUG" / textAutoResize="WIDTH_AND_HEIGHT".`,
        })
      }
    }

    // 2. 子元素越界检测
    if (node.parentId && node.parentId !== pageId) {
      const parent = editor.getNode(node.parentId)
      if (parent && parent.type === 'FRAME' && !ignoredSet.has(parent.id)) {
        const overflowRight = node.x + node.width > parent.width + 2
        const overflowBottom = node.y + node.height > parent.height + 2
        if (node.x < -2 || node.y < -2 || overflowRight || overflowBottom) {
          issues.push({
            code: 'child-out-of-bounds',
            severity: 'warning',
            nodeId: node.id,
            nodeName: node.name,
            message: `Child "${node.name}" (${Math.round(node.x)},${Math.round(node.y)} ${Math.round(node.width)}x${Math.round(node.height)}) extends outside parent frame "${parent.name}" (${Math.round(parent.width)}x${Math.round(parent.height)}).`,
            suggestion: `Clamp x/y/width/height inside "${parent.name}" (${Math.round(parent.width)}x${Math.round(parent.height)}) or set widthSizing="FILL" on Auto Layout children.`,
          })
        }
      }
    }

    // 3. 漏传 parentId 的浮层检测
    if (node.parentId === pageId && node.type !== 'FRAME') {
      const box: Box = { x: node.x, y: node.y, w: node.width, h: node.height }
      const enclosing = topFrames.find((frame) =>
        containsCenter({ x: frame.x, y: frame.y, w: frame.width, h: frame.height }, box)
      )
      if (enclosing) {
        issues.push({
          code: 'missing-parent',
          severity: 'warning',
          nodeId: node.id,
          nodeName: node.name,
          message: `"${node.name}" sits visually inside frame "${enclosing.name}" (${enclosing.id}) without parentId.`,
          suggestion: `Call pencil_reparent_nodes with [{ id: "${node.id}", parentId: "${enclosing.id}", preserveWorldPosition: true }].`,
        })
      }
    }

    // 4. 容器 Auto Layout 建议与同级碰撞检测（自动豁免图表 VECTOR 路径叠加与底板文字）
    if (node.type === 'FRAME') {
      const children = editor
        .getChildren(node.id)
        .filter((child) => child.visible && !ignoredSet.has(child.id))
      if (children.length >= 2 && node.layoutMode === 'NONE') {
        const hasVectorOverlay = children.some((child) => child.type === 'VECTOR')
        if (!hasVectorOverlay) {
          issues.push({
            code: 'non-autolayout-container',
            severity: 'info',
            nodeId: node.id,
            nodeName: node.name,
            message: `Frame "${node.name}" has ${children.length} children without Auto Layout.`,
            suggestion: `Set layoutMode ("VERTICAL" or "HORIZONTAL") + itemSpacing + padding via pencil_update_nodes.`,
          })
        }

        for (let i = 0; i < children.length; i += 1) {
          for (let j = i + 1; j < children.length; j += 1) {
            const a = children[i]
            const b = children[j]
            if (isIntentionalOverlay(a, b)) continue
            const area = overlapArea(
              { x: a.x, y: a.y, w: a.width, h: a.height },
              { x: b.x, y: b.y, w: b.width, h: b.height }
            )
            const smallerArea = Math.min(a.width * a.height, b.width * b.height)
            if (smallerArea > 0 && area / smallerArea > 0.35) {
              issues.push({
                code: 'overlapping-siblings',
                severity: 'warning',
                nodeId: b.id,
                nodeName: b.name,
                message: `Sibling "${b.name}" overlaps "${a.name}" by ${Math.round((area / smallerArea) * 100)}% inside "${node.name}".`,
                suggestion: `Enable Auto Layout on "${node.name}", adjust "${b.name}" x/y, or pass ignoreNodeIds: ["${b.id}"] if overlap is intentional.`,
              })
            }
          }
        }
      }
    }
  }

  const allowedRules = options.rules?.length ? new Set(options.rules) : null
  const filtered = issues.filter((issue) => {
    if (options.minSeverity === 'warning' && issue.severity !== 'warning') return false
    if (allowedRules && !allowedRules.has(issue.code)) return false
    return true
  })

  return {
    ok: filtered.filter((item) => item.severity === 'warning').length === 0,
    nodeCount: layers.length,
    issueCount: filtered.length,
    issues: filtered,
  }
}
