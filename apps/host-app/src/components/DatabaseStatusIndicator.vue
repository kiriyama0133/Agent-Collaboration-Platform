<script setup lang="ts">
import { computed, onMounted } from 'vue'
import {
  getDatabaseEngineMeta,
  useDatabaseConnection,
} from '../composables/useDatabaseConnection'
import DatabaseIcon from './DatabaseIcon.vue'

const emit = defineEmits<{ openSettings: [] }>()

const { status, available, init } = useDatabaseConnection()

onMounted(() => {
  void init()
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
  if (!available.value) return 'DB 仅桌面端'
  const s = status.value
  switch (s.state) {
    case 'connected':
      return typeof s.latencyMs === 'number'
        ? `${engineMeta.value.shortLabel} · ${s.latencyMs}ms`
        : engineMeta.value.shortLabel
    case 'connecting':
      return `${engineMeta.value.shortLabel} 连接中…`
    case 'error':
      return `${engineMeta.value.shortLabel} 未连接`
    case 'disconnected':
      return `${engineMeta.value.shortLabel} 已断开`
    default:
      return 'DB 未配置'
  }
})

const tooltipText = computed(() => {
  const s = status.value
  if (!available.value) return '外部数据库连接仅在桌面端可用'
  if (s.state === 'unconfigured') return '外部数据库未启用（点击前往设置配置）'
  const target =
    s.engine === 'sqlite'
      ? s.database || 'SQLite'
      : `${s.host ?? '127.0.0.1'}:${s.port ?? engineMeta.value.defaultPort}/${s.database ?? ''}`
  const parts = [
    `${engineMeta.value.label} (${target})`,
    s.serverVersion ? `版本: ${s.serverVersion}` : null,
    s.pgvectorVersion ? `pgvector: v${s.pgvectorVersion}` : null,
    typeof s.latencyMs === 'number' ? `延迟: ${s.latencyMs}ms` : null,
    s.error ? `提示: ${s.error}` : null,
    '点击打开数据库设置',
  ].filter(Boolean)
  return parts.join('\n')
})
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
    @click="emit('openSettings')"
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
