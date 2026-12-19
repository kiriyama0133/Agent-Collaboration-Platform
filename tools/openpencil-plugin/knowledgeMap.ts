import type { OpenPencilNode } from './index'

export type KnowledgeNodeStatus = 'mastered' | 'in_progress' | 'not_started' | 'skipped'

export interface KnowledgeMapNodeInput {
  id: string
  label: string
  summary?: string
  status?: KnowledgeNodeStatus
}

export interface KnowledgeMapEdgeInput {
  from: string
  to: string
  label?: string
}

export interface KnowledgeMapBuildInput {
  title: string
  summary?: string
  nodes: KnowledgeMapNodeInput[]
  edges: KnowledgeMapEdgeInput[]
}

const NODE_W = 240
const NODE_H = 104
const COL_GAP = 88
const ROW_GAP = 32
const PAD_X = 48
const PAD_TOP = 112
const PAD_BOTTOM = 48

const STATUS_STYLE: Record<
  KnowledgeNodeStatus,
  { fill: string; stroke: string; badgeFill: string; badgeText: string; badgeLabel: string }
> = {
  mastered: {
    fill: '#f0fdf4',
    stroke: '#16a34a',
    badgeFill: '#dcfce7',
    badgeText: '#15803d',
    badgeLabel: '已掌握',
  },
  in_progress: {
    fill: '#f5f2fa',
    stroke: '#69499a',
    badgeFill: '#e8d6fe',
    badgeText: '#513181',
    badgeLabel: '学习中',
  },
  skipped: {
    fill: '#f8fafc',
    stroke: '#cbd5e1',
    badgeFill: '#e2e8f0',
    badgeText: '#64748b',
    badgeLabel: '已跳过',
  },
  not_started: {
    fill: '#ffffff',
    stroke: '#ccc3d2',
    badgeFill: '#f3ecf4',
    badgeText: '#4a4550',
    badgeLabel: '待学习',
  },
}

/**
 * 将结构化知识图谱（nodes + edges + status）通过确定性拓扑分层算法转换为 OpenPencil 节点树。
 */
export function buildKnowledgeMapNodes(
  input: KnowledgeMapBuildInput
): Array<Partial<OpenPencilNode> & { tempId?: string; type: OpenPencilNode['type']; name: string }> {
  const { nodes, edges } = input
  const layerOf = new Map<string, number>()
  const inDeg = new Map<string, number>()
  const outgoing = new Map<string, string[]>()

  for (const node of nodes) {
    inDeg.set(node.id, 0)
    outgoing.set(node.id, [])
  }
  for (const edge of edges) {
    if (!inDeg.has(edge.from) || !inDeg.has(edge.to)) continue
    outgoing.get(edge.from)!.push(edge.to)
    inDeg.set(edge.to, (inDeg.get(edge.to) ?? 0) + 1)
  }

  const queue: string[] = []
  for (const node of nodes) {
    if ((inDeg.get(node.id) ?? 0) === 0) {
      layerOf.set(node.id, 0)
      queue.push(node.id)
    }
  }
  while (queue.length > 0) {
    const id = queue.shift()!
    const nextLayer = (layerOf.get(id) ?? 0) + 1
    for (const target of outgoing.get(id) ?? []) {
      const prev = layerOf.get(target) ?? -1
      if (nextLayer > prev) layerOf.set(target, nextLayer)
      const deg = (inDeg.get(target) ?? 1) - 1
      inDeg.set(target, deg)
      if (deg === 0) queue.push(target)
    }
  }

  const columns = new Map<number, KnowledgeMapNodeInput[]>()
  nodes.forEach((node, idx) => {
    const col = layerOf.get(node.id) ?? idx
    const bucket = columns.get(col) ?? []
    bucket.push(node)
    columns.set(col, bucket)
  })

  const sortedCols = [...columns.keys()].toSorted((a, b) => a - b)
  const maxRows = Math.max(1, ...sortedCols.map((c) => columns.get(c)!.length))
  const contentHeight = maxRows * NODE_H + (maxRows - 1) * ROW_GAP
  const rootWidth = Math.max(760, PAD_X * 2 + sortedCols.length * NODE_W + (sortedCols.length - 1) * COL_GAP)
  const rootHeight = PAD_TOP + contentHeight + PAD_BOTTOM

  const result: Array<Partial<OpenPencilNode> & { tempId?: string; type: OpenPencilNode['type']; name: string }> = [
    {
      tempId: 'km_root',
      type: 'frame',
      name: `Knowledge Map · ${input.title}`,
      x: 80,
      y: 80,
      width: rootWidth,
      height: rootHeight,
      fill: '#fef7ff',
      stroke: '#e2daee',
      strokeWidth: 1.5,
      radius: 20,
      clipsContent: true,
    },
    {
      parentId: 'km_root',
      type: 'text',
      name: 'Map Title',
      x: PAD_X,
      y: 28,
      width: rootWidth - PAD_X * 2,
      height: 34,
      text: input.title,
      fontSize: 22,
      fontWeight: 700,
      fill: '#1d1a20',
      textAutoResize: 'HEIGHT',
    },
    {
      parentId: 'km_root',
      type: 'text',
      name: 'Map Subtitle',
      x: PAD_X,
      y: 64,
      width: rootWidth - PAD_X * 2,
      height: 22,
      text: input.summary?.trim() || `${nodes.length} 个核心知识点 · ${edges.length} 条依赖关系`,
      fontSize: 13,
      fontWeight: 400,
      fill: '#66587a',
      textAutoResize: 'HEIGHT',
    },
  ]

  const posById = new Map<string, { x: number; y: number }>()
  sortedCols.forEach((colKey, colIdx) => {
    const colNodes = columns.get(colKey)!
    const colHeight = colNodes.length * NODE_H + (colNodes.length - 1) * ROW_GAP
    const startY = PAD_TOP + Math.round((contentHeight - colHeight) / 2)
    const x = PAD_X + colIdx * (NODE_W + COL_GAP)

    colNodes.forEach((node, rowIdx) => {
      const y = startY + rowIdx * (NODE_H + ROW_GAP)
      posById.set(node.id, { x, y })
      const status: KnowledgeNodeStatus = node.status ?? 'not_started'
      const style = STATUS_STYLE[status]
      const cardTempId = `km_card_${node.id}`

      result.push(
        {
          tempId: cardTempId,
          parentId: 'km_root',
          type: 'frame',
          name: `Node · ${node.label}`,
          x,
          y,
          width: NODE_W,
          height: NODE_H,
          fill: style.fill,
          stroke: style.stroke,
          strokeWidth: status === 'in_progress' ? 2.2 : 1.2,
          radius: 14,
        },
        {
          parentId: cardTempId,
          type: 'rect',
          name: 'Status Pill',
          x: 14,
          y: 12,
          width: 54,
          height: 20,
          fill: style.badgeFill,
          radius: 10,
        },
        {
          parentId: cardTempId,
          type: 'text',
          name: 'Status Label',
          x: 14,
          y: 15,
          width: 54,
          height: 15,
          text: style.badgeLabel,
          fontSize: 10,
          fontWeight: 600,
          fill: style.badgeText,
          textAlign: 'CENTER',
        },
        {
          parentId: cardTempId,
          type: 'text',
          name: 'Node Title',
          x: 14,
          y: 38,
          width: NODE_W - 28,
          height: 22,
          text: node.label,
          fontSize: 14,
          fontWeight: 600,
          fill: '#1d1a20',
          maxLines: 1,
        },
        {
          parentId: cardTempId,
          type: 'text',
          name: 'Node Summary',
          x: 14,
          y: 62,
          width: NODE_W - 28,
          height: 32,
          text: (node.summary ?? '').trim() || '核心概念节点',
          fontSize: 11,
          fontWeight: 400,
          fill: '#4a4550',
          lineHeight: 15,
          maxLines: 2,
        }
      )
    })
  })

  edges.forEach((edge, idx) => {
    const from = posById.get(edge.from)
    const to = posById.get(edge.to)
    if (!from || !to) return

    const x1 = from.x + NODE_W
    const y1 = from.y + NODE_H / 2
    const x2 = to.x
    const y2 = to.y + NODE_H / 2
    const minX = Math.min(x1, x2) - 8
    const minY = Math.min(y1, y2) - 8
    const w = Math.max(16, Math.abs(x2 - x1) + 16)
    const h = Math.max(16, Math.abs(y2 - y1) + 16)
    const lx1 = x1 - minX
    const ly1 = y1 - minY
    const lx2 = x2 - minX
    const ly2 = y2 - minY
    const cx = (lx1 + lx2) / 2

    result.push({
      parentId: 'km_root',
      type: 'path',
      name: `Edge ${idx + 1} · ${edge.from}→${edge.to}`,
      x: minX,
      y: minY,
      width: w,
      height: h,
      stroke: '#7b7481',
      strokeWidth: 1.6,
      pathData: `M ${lx1} ${ly1} C ${cx} ${ly1} ${cx} ${ly2} ${lx2} ${ly2}`,
      viewBox: `0 0 ${w} ${h}`,
    })

    if (edge.label) {
      result.push({
        parentId: 'km_root',
        type: 'text',
        name: `Edge Label ${idx + 1}`,
        x: Math.round((x1 + x2) / 2 - 40),
        y: Math.round((y1 + y2) / 2 - 18),
        width: 80,
        height: 16,
        text: edge.label,
        fontSize: 10,
        fontWeight: 500,
        fill: '#66587a',
        textAlign: 'CENTER',
      })
    }
  })

  return result
}
