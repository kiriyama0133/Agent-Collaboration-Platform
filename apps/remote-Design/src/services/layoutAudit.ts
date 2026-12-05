import type { Editor } from '@open-pencil/core'
import type {
  LayoutAuditIssueDto,
  LayoutAuditOptions,
  LayoutAuditReportDto,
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

function isIntentionalLabelOnShape(
  a: { type: string; x: number; y: number; width: number; height: number },
  b: { type: string; x: number; y: number; width: number; height: number }
): boolean {
  const shapeTypes = new Set(['RECTANGLE', 'ELLIPSE'])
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
 * 文本精确度量：基于 Canvas 2D 字体测量计算单行/折行后的像素宽高，
 * 避免 AI 盲猜按钮文字宽度或文本高度导致截断与溢出。
 */
export function measureTextMetrics(
  text: string,
  fontSize: number,
  maxWidth?: number
): TextMeasurementResult {
  const safeFontSize = Math.max(8, fontSize || 14)
  const lineHeight = Math.ceil(safeFontSize * 1.4)
  const ctx = getMeasureContext()
  if (ctx) {
    ctx.font = `${safeFontSize}px Inter, system-ui, -apple-system, sans-serif`
  }

  const widthOf = (segment: string): number => {
    if (ctx) return ctx.measureText(segment).width
    let width = 0
    for (const ch of segment) {
      width += ch.charCodeAt(0) > 255 ? safeFontSize : safeFontSize * 0.58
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

    // 逐字符/词折行统计，兼容中英文混排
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

/**
 * 布局体检器：在 AI 视觉自检前发现文字溢出、子元素越界、未嵌套进父 Frame 的浮层、
 * 以及非 Auto Layout 容器内的同级重叠；自动排除“文字/图标刻意叠在按钮底板上”的误报噪音，
 * 并支持按规则与严重级别过滤。
 */
export function auditCurrentPageLayout(
  editor: Editor,
  options: LayoutAuditOptions = {}
): LayoutAuditReportDto {
  editor.layOutStaleCurrentPage()
  const pageId = editor.state.currentPageId
  const layers = editor.getLayerTree()
  const issues: LayoutAuditIssueDto[] = []

  const topFrames = editor
    .getChildren(pageId)
    .filter((node) => node.type === 'FRAME' && node.visible)

  for (const { node } of layers) {
    if (!node.visible) continue

    // 1. 精确文本溢出检测
    if (node.type === 'TEXT' && node.text) {
      const metrics = measureTextMetrics(node.text, node.fontSize || 14, Math.max(node.width, 1))
      if (node.width < (node.fontSize || 14) * 1.4 || metrics.height > node.height + 6) {
        issues.push({
          code: 'text-likely-overflow',
          severity: 'warning',
          nodeId: node.id,
          nodeName: node.name,
          message: `Text "${node.text.slice(0, 24)}" may overflow its ${Math.round(node.width)}x${Math.round(node.height)} box (measured ~${metrics.width}x${metrics.height}px, ${metrics.lineCount} lines).`,
        })
      }
    }

    // 2. 子元素越界检测
    if (node.parentId && node.parentId !== pageId) {
      const parent = editor.getNode(node.parentId)
      if (parent && parent.type === 'FRAME') {
        const overflowRight = node.x + node.width > parent.width + 2
        const overflowBottom = node.y + node.height > parent.height + 2
        if (node.x < -2 || node.y < -2 || overflowRight || overflowBottom) {
          issues.push({
            code: 'child-out-of-bounds',
            severity: 'warning',
            nodeId: node.id,
            nodeName: node.name,
            message: `Child "${node.name}" (${Math.round(node.x)},${Math.round(node.y)} ${Math.round(node.width)}x${Math.round(node.height)}) extends outside parent frame "${parent.name}" (${Math.round(parent.width)}x${Math.round(parent.height)}).`,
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
          message: `"${node.name}" sits visually inside frame "${enclosing.name}" (${enclosing.id}) without parentId. Nest it with parentId so exports and Auto Layout work properly.`,
        })
      }
    }

    // 4. 容器 Auto Layout 建议与同级碰撞检测（排除合法的文字/图标压在按钮底板上）
    if (node.type === 'FRAME') {
      const children = editor.getChildren(node.id).filter((child) => child.visible)
      if (children.length >= 2 && node.layoutMode === 'NONE') {
        issues.push({
          code: 'non-autolayout-container',
          severity: 'info',
          nodeId: node.id,
          nodeName: node.name,
          message: `Frame "${node.name}" has ${children.length} children without Auto Layout. Consider setting layoutMode ("VERTICAL" or "HORIZONTAL") + itemSpacing + padding.`,
        })

        for (let i = 0; i < children.length; i += 1) {
          for (let j = i + 1; j < children.length; j += 1) {
            const a = children[i]
            const b = children[j]
            if (isIntentionalLabelOnShape(a, b)) continue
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
