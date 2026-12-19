<script setup lang="ts">
import { computed } from 'vue'
import type {
  MafStudyKnowledgeGraphDto,
  MafStudyUnitDto,
  MafStudyUnitMastery,
} from '../../contracts/maf'

const props = withDefaults(
  defineProps<{
    graph: MafStudyKnowledgeGraphDto
    units?: MafStudyUnitDto[]
    activeUnitId?: string | null
    interactive?: boolean
  }>(),
  {
    units: () => [],
    activeUnitId: null,
    interactive: false,
  }
)

const emit = defineEmits<{ selectUnit: [unitId: string] }>()

const NODE_W = 148
const NODE_H = 44
const COL_GAP = 42
const ROW_GAP = 16
const PAD = 16

interface PositionedNode {
  id: string
  unitId: string
  label: string
  summary: string
  mastery: MafStudyUnitMastery
  isActive: boolean
  x: number
  y: number
}

interface PositionedEdge {
  key: string
  path: string
  label?: string | null
  labelX: number
  labelY: number
}

const layout = computed(() => {
  const nodes = props.graph.nodes ?? []
  const edges = props.graph.edges ?? []
  if (nodes.length === 0) {
    return { width: 320, height: 80, nodes: [] as PositionedNode[], edges: [] as PositionedEdge[] }
  }

  const masteryByUnitId = new Map<string, MafStudyUnitMastery>()
  for (const unit of props.units) {
    masteryByUnitId.set(unit.id, unit.mastery)
  }

  // 确定性拓扑分层（BFS），避免随机力导向布局抖动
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

  const columns = new Map<number, typeof nodes>()
  nodes.forEach((node, index) => {
    const col = layerOf.get(node.id) ?? index
    const bucket = columns.get(col) ?? []
    bucket.push(node)
    columns.set(col, bucket)
  })

  const sortedCols = [...columns.keys()].toSorted((a, b) => a - b)
  const maxRows = Math.max(1, ...sortedCols.map((c) => columns.get(c)!.length))
  const totalHeight = PAD * 2 + maxRows * NODE_H + (maxRows - 1) * ROW_GAP
  const totalWidth = PAD * 2 + sortedCols.length * NODE_W + (sortedCols.length - 1) * COL_GAP

  const positionedNodes: PositionedNode[] = []
  const posById = new Map<string, PositionedNode>()

  sortedCols.forEach((colKey, colIdx) => {
    const colNodes = columns.get(colKey)!
    const colHeight = colNodes.length * NODE_H + (colNodes.length - 1) * ROW_GAP
    const startY = (totalHeight - colHeight) / 2
    const x = PAD + colIdx * (NODE_W + COL_GAP)

    colNodes.forEach((node, rowIdx) => {
      const unitId = node.unitId || node.id
      const mastery = masteryByUnitId.get(unitId) ?? 'not_started'
      const isActive = Boolean(props.activeUnitId && unitId === props.activeUnitId)
      const item: PositionedNode = {
        id: node.id,
        unitId,
        label: node.label,
        summary: node.summary,
        mastery,
        isActive,
        x,
        y: startY + rowIdx * (NODE_H + ROW_GAP),
      }
      positionedNodes.push(item)
      posById.set(node.id, item)
    })
  })

  const positionedEdges: PositionedEdge[] = []
  edges.forEach((edge, idx) => {
    const from = posById.get(edge.from)
    const to = posById.get(edge.to)
    if (!from || !to) return
    const x1 = from.x + NODE_W
    const y1 = from.y + NODE_H / 2
    const x2 = to.x
    const y2 = to.y + NODE_H / 2
    const cx = (x1 + x2) / 2
    positionedEdges.push({
      key: `${edge.from}->${edge.to}-${idx}`,
      path: `M ${x1} ${y1} C ${cx} ${y1}, ${cx} ${y2}, ${x2} ${y2}`,
      label: edge.label,
      labelX: cx,
      labelY: (y1 + y2) / 2 - 4,
    })
  })

  return { width: totalWidth, height: totalHeight, nodes: positionedNodes, edges: positionedEdges }
})

function nodeRectClass(node: PositionedNode): string {
  if (node.isActive || node.mastery === 'in_progress') {
    return 'fill-primary/12 stroke-primary'
  }
  if (node.mastery === 'mastered') {
    return 'fill-emerald-500/12 stroke-emerald-500/70'
  }
  if (node.mastery === 'skipped') {
    return 'fill-muted/40 stroke-border opacity-60'
  }
  return 'fill-card stroke-border'
}

function nodeTextClass(node: PositionedNode): string {
  if (node.isActive || node.mastery === 'in_progress') return 'fill-primary font-semibold'
  if (node.mastery === 'mastered') return 'fill-emerald-700 dark:fill-emerald-300 font-medium'
  return 'fill-foreground'
}

function truncateLabel(text: string): string {
  return text.length <= 14 ? text : `${text.slice(0, 13)}…`
}
</script>

<template>
  <div class="overflow-x-auto rounded-lg border border-border/70 bg-muted/20 p-1.5">
    <svg
      :width="layout.width"
      :height="layout.height"
      :viewBox="`0 0 ${layout.width} ${layout.height}`"
      class="block min-w-full"
    >
      <defs>
        <marker
          id="study-arrow"
          viewBox="0 0 10 10"
          refX="8"
          refY="5"
          markerWidth="6"
          markerHeight="6"
          orient="auto-start-reverse"
        >
          <path d="M 0 1 L 8 5 L 0 9 z" class="fill-muted-foreground/60" />
        </marker>
      </defs>

      <g v-for="edge in layout.edges" :key="edge.key">
        <path
          :d="edge.path"
          fill="none"
          class="stroke-muted-foreground/50"
          stroke-width="1.3"
          marker-end="url(#study-arrow)"
        />
        <text
          v-if="edge.label"
          :x="edge.labelX"
          :y="edge.labelY"
          text-anchor="middle"
          class="fill-muted-foreground text-[9.5px]"
        >
          {{ edge.label }}
        </text>
      </g>

      <g
        v-for="node in layout.nodes"
        :key="node.id"
        :class="interactive ? 'cursor-pointer' : ''"
        @click="interactive && emit('selectUnit', node.unitId)"
      >
        <title>{{ node.label }}{{ node.summary ? `：${node.summary}` : '' }}</title>
        <rect
          :x="node.x"
          :y="node.y"
          :width="NODE_W"
          :height="NODE_H"
          rx="9"
          :stroke-width="node.isActive ? 2 : 1.2"
          :stroke-dasharray="node.mastery === 'skipped' ? '4 3' : undefined"
          :class="nodeRectClass(node)"
        />
        <text
          :x="node.x + 12"
          :y="node.y + 19"
          class="text-[11px]"
          :class="nodeTextClass(node)"
        >
          {{ truncateLabel(node.label) }}
        </text>
        <text
          :x="node.x + 12"
          :y="node.y + 34"
          class="fill-muted-foreground text-[9.5px]"
        >
          {{
            node.isActive || node.mastery === 'in_progress'
              ? '当前学习中'
              : node.mastery === 'mastered'
                ? '已掌握'
                : node.mastery === 'skipped'
                  ? '已跳过'
                  : '待学习'
          }}
        </text>
      </g>
    </svg>
  </div>
</template>
