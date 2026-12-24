<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { Cpu } from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import { OLLAMA_ICON_URL, useRagOllama } from '../services/ragOllama'

const { t } = useRagI18n()
const host = useRemoteHost()
const { ollamaStatus, available, loadAll, subscribeStatusPolling } = useRagOllama(host?.ipc.maf)

const iconFailed = ref(false)
let stopPolling: (() => void) | null = null

onMounted(() => {
  void loadAll()
  stopPolling = subscribeStatusPolling()
})

onBeforeUnmount(() => {
  stopPolling?.()
  stopPolling = null
})

const dotClass = computed(() => {
  switch (ollamaStatus.value.state) {
    case 'connected':
      return 'bg-emerald-500'
    case 'connecting':
      return 'bg-amber-500 animate-pulse'
    case 'error':
      return 'bg-destructive'
    default:
      return 'bg-muted-foreground/40'
  }
})

const labelText = computed(() => {
  if (!available.value) return t('dock.ollamaDesktopOnly')
  const s = ollamaStatus.value
  switch (s.state) {
    case 'connected':
      return typeof s.latencyMs === 'number' ? `Ollama · ${s.latencyMs}ms` : 'Ollama'
    case 'connecting':
      return t('dock.ollamaConnecting')
    case 'error':
      return t('dock.ollamaError')
    case 'disconnected':
      return t('dock.ollamaDisconnected')
    default:
      return t('dock.ollamaUnconfigured')
  }
})

const shortModelName = computed(() => {
  const name = ollamaStatus.value.embeddingModel?.trim()
  if (!name) return ''
  return name.endsWith(':latest') ? name.slice(0, -7) : name
})

const tooltipText = computed(() => {
  const s = ollamaStatus.value
  if (!available.value) return t('dock.ollamaTooltipDesktopOnly')
  if (s.state === 'unconfigured') return t('dock.ollamaTooltipUnconfigured')
  const modelText = s.embeddingModel
    ? t('dock.ollamaTooltipModel', {
        model: `${s.embeddingModel}${s.embeddingDimensions ? ` (${s.embeddingDimensions}d)` : ''}`,
      })
    : t('dock.ollamaTooltipNoModel')
  return [
    `Ollama (${s.baseUrl})`,
    s.version ? t('dock.dbTooltipVersion', { version: `v${s.version}` }) : null,
    modelText,
    typeof s.latencyMs === 'number' ? t('dock.dbTooltipLatency', { ms: s.latencyMs }) : null,
    s.error ? t('dock.dbTooltipHint', { error: s.error }) : null,
    t('dock.ollamaTooltipAction'),
  ]
    .filter(Boolean)
    .join('\n')
})

function openRagSettings() {
  host?.openSettings('remote:remote-rag:rag-database')
}
</script>

<template>
  <button
    type="button"
    :title="tooltipText"
    class="inline-flex h-5 shrink-0 cursor-pointer items-center gap-1.5 rounded px-1.5 text-[11px] transition-colors hover:bg-accent hover:text-accent-foreground"
    :class="
      ollamaStatus.state === 'connected'
        ? 'text-foreground/85'
        : ollamaStatus.state === 'error'
          ? 'text-destructive'
          : 'text-muted-foreground'
    "
    @click="openRagSettings"
  >
    <span class="size-1.5 shrink-0 rounded-full" :class="dotClass" />
    <img
      v-if="!iconFailed"
      :src="OLLAMA_ICON_URL"
      alt="Ollama"
      class="size-3 shrink-0 object-contain"
      loading="lazy"
      @error="iconFailed = true"
    />
    <Cpu v-else class="size-3 shrink-0 text-primary" />
    <span class="truncate font-medium">{{ labelText }}</span>
    <span
      v-if="ollamaStatus.state === 'connected' && shortModelName"
      class="max-w-28 truncate rounded bg-primary/12 px-1 py-px font-mono text-[9.5px] font-medium text-primary"
    >
      {{ shortModelName }}
    </span>
  </button>
</template>
