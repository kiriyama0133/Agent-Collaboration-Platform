<script setup lang="ts">
import { ref } from 'vue'
import {
  HOST_APPS_CAPABILITY_ID,
  useCapability,
  type HostAppsCapability,
  type PluginUiMountProps,
} from '@kiriyama-agent/plugin-tool/ui'
import { buildKnowledgeMapNodes, type KnowledgeNodeStatus } from '../knowledgeMap'
import { OPENPENCIL_BRIDGE_CAPABILITY_ID } from './index'

interface OpenPencilKnowledgeBridge {
  createCanvas(name?: string, switchTo?: boolean): Promise<{ id: string; name: string }>
  createNodes(
    nodes: unknown[],
    options?: { canvasId?: string; responseMode?: 'summary' | 'full' }
  ): { createdCount: number }
}

/** 仅声明本插件在 `study:header-actions` 槽位中实际消费的最小结构化子类型 */
interface StudyHeaderContextLike {
  readonly disabled?: boolean
  readonly learningObjective: string
  readonly graph: {
    readonly nodes: ReadonlyArray<{ id: string; label: string; summary?: string; unitId?: string | null }>
    readonly edges: ReadonlyArray<{ from: string; to: string; label?: string | null }>
  }
  readonly units: ReadonlyArray<{ id: string; concept: string; objective: string; mastery: string }>
  readonly activeUnitId: string | null
}

const props = defineProps<PluginUiMountProps<StudyHeaderContextLike>>()

const liveBridge = useCapability<OpenPencilKnowledgeBridge>(OPENPENCIL_BRIDGE_CAPABILITY_ID)
const hostApps = useCapability<HostAppsCapability>(HOST_APPS_CAPABILITY_ID)
const syncing = ref(false)

function normalizeStatus(mastery: string | undefined, isActive: boolean): KnowledgeNodeStatus {
  if (mastery === 'mastered') return 'mastered'
  if (mastery === 'skipped') return 'skipped'
  if (isActive || mastery === 'in_progress') return 'in_progress'
  return 'not_started'
}

async function waitForBridge(timeoutMs = 3500): Promise<OpenPencilKnowledgeBridge | null> {
  if (liveBridge.value) return liveBridge.value
  const deadline = Date.now() + timeoutMs
  while (Date.now() < deadline) {
    await new Promise((r) => setTimeout(r, 120))
    if (liveBridge.value) return liveBridge.value
  }
  return null
}

async function handleSyncToCanvas() {
  if (syncing.value || props.context.disabled) return
  syncing.value = true

  try {
    let bridge = liveBridge.value
    const host = hostApps.value

    // 若画布微应用尚未挂载，通过宿主应用操作能力先激活它，再等待桥就绪
    if (!bridge && host) {
      const navigated = await host.navigate('remote-design')
      if (navigated) {
        bridge = (await waitForBridge()) ?? undefined
      }
    }

    if (!bridge) {
      host?.notify({
        type: 'warning',
        title: '无法打开 OpenPencil 画布',
        description: '请确认 OpenPencil 微应用已安装并启用。',
      })
      return
    }

    const { learningObjective, graph, units, activeUnitId } = props.context
    const unitMap = new Map(units.map((u) => [u.id, u]))

    const nodes = graph.nodes.map((node) => {
      const unitId = node.unitId ?? node.id
      const unit = unitMap.get(unitId)
      return {
        id: node.id,
        label: node.label,
        summary: node.summary || unit?.objective || '',
        status: normalizeStatus(unit?.mastery, unitId === activeUnitId),
      }
    })

    const edges = graph.edges.map((edge) => ({
      from: edge.from,
      to: edge.to,
      label: edge.label ?? undefined,
    }))

    const title = learningObjective.trim() || '知识图谱'
    const created = await bridge.createCanvas(`知识图谱 · ${title.slice(0, 28)}`, true)
    const builtNodes = buildKnowledgeMapNodes({ title, nodes, edges })
    bridge.createNodes(builtNodes, { canvasId: created.id, responseMode: 'summary' })

    if (host) {
      await host.navigate('remote-design')
      host.notify({
        type: 'success',
        title: '知识图谱已同步至 OpenPencil',
        description: `已新建画布「${created.name}」（${nodes.length} 个节点）`,
      })
    }
  } catch (err) {
    hostApps.value?.notify({
      type: 'error',
      title: '同步知识图谱失败',
      description: err instanceof Error ? err.message : String(err),
    })
  } finally {
    syncing.value = false
  }
}
</script>

<template>
  <button
    type="button"
    :disabled="props.context.disabled || syncing"
    title="在 OpenPencil 中新建画布并绘制当前知识图谱"
    class="inline-flex h-5 shrink-0 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-1.5 text-[10px] text-muted-foreground transition-colors hover:border-primary/40 hover:text-primary disabled:opacity-45"
    @click="handleSyncToCanvas"
  >
    <svg
      class="size-2.5 shrink-0"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      stroke-width="2"
      stroke-linecap="round"
      stroke-linejoin="round"
    >
      <path d="M12 19l7-7 3 3-7 7-3-3z" />
      <path d="M18 13l-1.5-7.5L2 2l3.5 14.5L13 18l5-5z" />
      <path d="M2 2l7.586 7.586" />
      <circle cx="11" cy="11" r="2" />
    </svg>
    <span>{{ syncing ? '同步中…' : '画布图谱' }}</span>
  </button>
</template>
