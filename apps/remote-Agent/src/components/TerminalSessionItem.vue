<script setup lang="ts">
import { useI18n } from '@agent/locales'
import type { TerminalSession } from '../stores/agentTerminalStore'

/** 一条命令的样子。分组只看状态，展示细节全在这里，免得两组各写一遍 */
defineProps<{ session: TerminalSession }>()

const { t } = useI18n()

const STATUS_CLASS: Record<TerminalSession['status'], string> = {
  running: 'bg-sky-500',
  succeeded: 'bg-emerald-500',
  failed: 'bg-destructive',
}

function statusText(session: TerminalSession): string {
  if (session.status === 'running') return t('agent.terminal.running')
  if (session.timedOut) return t('agent.terminal.timedOut')
  if (session.status === 'succeeded') return t('agent.terminal.succeeded')
  return t('agent.terminal.failed')
}

function meta(session: TerminalSession): string[] {
  const parts = [session.cwd]

  // 降级文案里已经带了实际壳名，再单独列一遍会出现"powershell · 已降级到 powershell"
  if (session.shell && !session.degraded) parts.push(session.shell)
  if (session.elapsedMs !== undefined) parts.push(t('agent.terminal.duration', { seconds: (session.elapsedMs / 1000).toFixed(1) }))
  if (session.exitCode !== undefined) parts.push(t('agent.terminal.exit', { code: session.exitCode }))
  if (session.degraded && session.shell) parts.push(t('agent.terminal.degraded', { shell: session.shell }))

  return parts
}
</script>

<template>
  <article class="px-4 py-3">
    <header class="flex items-baseline gap-2">
      <span class="mt-1.5 size-1.5 shrink-0 rounded-full" :class="STATUS_CLASS[session.status]" />
      <code class="min-w-0 flex-1 truncate font-mono text-xs text-foreground" :title="session.command">
        {{ session.command }}
      </code>
      <span class="shrink-0 text-[11px] text-muted-foreground">{{ statusText(session) }}</span>
    </header>

    <div class="mt-1 flex flex-wrap gap-x-3 gap-y-0.5 ps-3.5 text-[11px] text-muted-foreground">
      <span v-for="part in meta(session)" :key="part">{{ part }}</span>
    </div>

    <!-- 终端输出按原样断行：包起来会把命令和它的输出挤成一团 -->
    <pre
      v-if="session.output"
      class="mt-2 max-h-72 overflow-auto rounded-md border border-border/60 bg-muted/40 p-2 font-mono text-[11.5px] leading-relaxed whitespace-pre text-foreground"
      >{{ session.output }}</pre
    >

    <p v-if="session.truncated" class="mt-1 text-[11px] text-muted-foreground">
      {{ t('agent.terminal.outputTruncated') }}
    </p>
  </article>
</template>
