import type { Editor } from '@open-pencil/core'

export interface LayoutAuditIssue {
  code:
    | 'child-out-of-bounds'
    | 'text-likely-overflow'
    | 'overlapping-siblings'
    | 'missing-parent'
    | 'non-autolayout-container'
  severity: 'warning' | 'info'
  nodeId: string
  nodeName: string
  message: string
}

export interface LayoutAuditReport {
  ok: boolean
  nodeCount: number
  issueCount: number
  issues: LayoutAuditIssue[]
}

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

function containsBox(outer: Box, inner: Box): boolean {
  const cx = inner.x + inner.w / 2
  const cy = inner.y + inner.h / 2
  return cx >= outer.x && cx <= outer.x + outer.w && cy >= outer.y && cy <= outer.y + outer.h
}

/**
 * 布局体检器：在 AI 截图自检前发现文字溢出、子元素越界、未嵌套进父 Frame 的浮层、
 * 以及非 Auto Layout 容器内的同级重叠，帮助模型主动修复版面问题。
 */
export function auditCurrentPageLayout(editor: Editor): LayoutAuditReport {
  editor.layOutStaleCurrentPage()
  const pageId = editor.state.currentPageId
  const layers = editor.getLayerTree()
  const issues: LayoutAuditIssue[] = []

  const topFrames = editor
    .getChildren(pageId)
    .filter((node) => node.type === 'FRAME' && node.visible)

  for (const { node } of layers) {
    if (!node.visible) continue

    // 1. 检查文本是否可能超出自身宽度或高度
    if (node.type === 'TEXT' && node.text) {
      const fontSize = node.fontSize || 14
      const approxCharWidth = fontSize * 0.62
      const lines = node.text.split('\n')
      const maxLineWidth = Math.max(...lines.map((line) => line.length * approxCharWidth))
      const wrappedLines = Math.max(lines.length, Math.ceil(maxLineWidth / Math.max(node.width, 1)))
      const estimatedHeight = wrappedLines * fontSize * 1.35
      if (node.width < fontSize * 1.5 || estimatedHeight > node.height * 1.35 + 8) {
        issues.push({
          code: 'text-likely-overflow',
          severity: 'warning',
          nodeId: node.id,
          nodeName: node.name,
          message: `Text "${node.text.slice(0, 24)}" may overflow its ${Math.round(node.width)}x${Math.round(node.height)} box (estimated height ~${Math.round(estimatedHeight)}px).`,
        })
      }
    }

    // 2. 检查子元素是否超出父 Frame 边界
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

    // 3. 检查顶层非 Frame 元素是否视觉上落在某个顶层 Frame 内但忘了设置 parentId
    if (node.parentId === pageId && node.type !== 'FRAME') {
      const box: Box = { x: node.x, y: node.y, w: node.width, h: node.height }
      const enclosing = topFrames.find((frame) =>
        containsBox({ x: frame.x, y: frame.y, w: frame.width, h: frame.height }, box)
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

    // 4. 检查 Frame 容器（>= 2 个子节点）是否缺少 Auto Layout 或同级重叠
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

  return {
    ok: issues.filter((item) => item.severity === 'warning').length === 0,
    nodeCount: layers.length,
    issueCount: issues.length,
    issues,
  }
}
