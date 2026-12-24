<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { useRagI18n } from '../locales'
import { registerRagSearchCapability } from '../services/ragCapability'
import { getDatabaseEngineMeta, useRagDatabase } from '../services/ragDatabase'
import DatabaseIcon from './DatabaseIcon.vue'

const { t } = useRagI18n()
const host = useRemoteHost()
const { status, available, loadAll, subscribeStatusPolling } = useRagDatabase(host?.ipc.maf)

let stopPolling: (() => void) | null = null
let disposeCapability: (() => void) | null = null

onMounted(() => {
  void loadAll()
  stopPolling = subscribeStatusPolling()
  disposeCapability = registerRagSearchCapability(host)
})

onBeforeUnmount(() => {
  stopPolling?.()
  stopPolling = null
  disposeCapability?.()
  disposeCapability = null
})

const engineMeta = computed(() => getDatabaseEngineMeta(status.value.engine))

const dotClass = computed(() => {
  switch (status.value.state) {
    case 'connected':
      return status.value.error ? 'bg-amber-500' : 'bg-emerald-500'
    case 'connecting':
      return 'bg-amber-500 animate-pulse'
    case 'error':
      return 'bg-destructive'
    default:
      return 'bg-muted-foreground/40'
  }
})

const labelText = computed(() => {
  if (!available.value) return t('dock.dbDesktopOnly')
  const s = status.value
  switch (s.state) {
    case 'connected':
      return typeof s.latencyMs === 'number'
        ? `${engineMeta.value.shortLabel} · ${s.latencyMs}ms`
        : engineMeta.value.shortLabel
    case 'connecting':
      return t('dock.dbConnecting', { engine: engineMeta.value.shortLabel })
    case 'error':
      return t('dock.dbError', { engine: engineMeta.value.shortLabel })
    case 'disconnected':
      return t('dock.dbDisconnected', { engine: engineMeta.value.shortLabel })
    default:
      return t('dock.dbUnconfigured')
  }
})

const tooltipText = computed(() => {
  const s = status.value
  if (!available.value) return t('dock.dbTooltipDesktopOnly')
  if (s.state === 'unconfigured') return t('dock.dbTooltipUnconfigured')
  const target =
    s.engine === 'sqlite_vec'
      ? s.database || 'SQLite-vec'
      : `${s.host ?? '127.0.0.1'}:${s.port ?? engineMeta.value.defaultPort}/${s.database ?? ''}`
  return [
    `${engineMeta.value.label} (${target})`,
    s.serverVersion ? t('dock.dbTooltipVersion', { version: s.serverVersion }) : null,
    s.pgvectorVersion ? `pgvector: v${s.pgvectorVersion}` : null,
    typeof s.latencyMs === 'number' ? t('dock.dbTooltipLatency', { ms: s.latencyMs }) : null,
    s.error ? t('dock.dbTooltipHint', { error: s.error }) : null,
    t('dock.dbTooltipAction'),
  ]
    .filter(Boolean)
    .join('\n')
})

function openDbSettings() {
  host?.openSettings('remote:remote-rag:rag-database')
}
</script>

<template>
  <button
    type="button"
    :title="tooltipText"
    class="inline-flex h-5 shrink-0 cursor-pointer items-center gap-1.5 rounded px-1.5 text-[11px] transition-colors hover:bg-accent hover:text-accent-foreground"
    :class="
      status.state === 'connected'
        ? 'text-foreground/85'
        : status.state === 'error'
          ? 'text-destructive'
          : 'text-muted-foreground'
    "
    @click="openDbSettings"
  >
    <span class="size-1.5 shrink-0 rounded-full" :class="dotClass" />
    <DatabaseIcon :engine="status.engine" size-class="size-3" />
    <span class="truncate font-medium">{{ labelText }}</span>
    <span
      v-if="status.state === 'connected' && status.pgvectorVersion"
      class="rounded bg-primary/12 px-1 py-px font-mono text-[9.5px] font-medium text-primary"
    >
      pgvector
    </span>
  </button>
</template>
