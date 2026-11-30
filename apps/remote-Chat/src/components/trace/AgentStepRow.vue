<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { Brain, LoaderCircle, Wrench, X } from 'lucide-vue-next'
import type { AgentStep } from '../../stores/chatStore'

const props = defineProps<{ step: AgentStep }>()

const { t } = useI18n()

const expanded = ref(false)

const title = computed(() =>
  props.step.kind === 'tool' ? (props.step.toolName ?? t('chat.trace.tool')) : t('chat.trace.thought')
)

const duration = computed(() => {
  if (props.step.durationMs === undefined) return ''
  return props.step.durationMs < 1000
    ? `${props.step.durationMs}ms`
    : `${(props.step.durationMs / 1000).toFixed(1)}s`
})

const argsText = computed(() =>
  props.step.args == null ? '' : JSON.stringify(props.step.args, null, 2)
)

// 推理文本可能很长，超过三行才折叠
const clippable = computed(
  () => props.step.content.length > 180 || props.step.content.split('\n').length > 3
)

const dotClass = computed(() => {
  if (props.step.status === 'failed') return 'border-destructive/40 bg-destructive/10 text-destructive'
  if (props.step.status === 'running') return 'border-primary/40 bg-primary/10 text-primary'
  return 'border-border bg-background text-muted-foreground'
})
</script>

<template>
  <!-- 竖线由伪元素画：从当前圆点连到下一个圆点，最后一项不画 -->
  <li
    class="relative pl-5 before:absolute before:left-[6.5px] before:top-4 before:-bottom-3 before:w-px before:bg-border last:before:hidden"
  >
    <span
      class="absolute left-0 top-0.5 flex size-3.5 items-center justify-center rounded-full border"
      :class="dotClass"
    >
      <LoaderCircle v-if="step.status === 'running'" class="size-2.5 animate-spin" />
      <X v-else-if="step.status === 'failed'" class="size-2.5" />
      <Wrench v-else-if="step.kind === 'tool'" class="size-2.5" />
      <Brain v-else class="size-2.5" />
    </span>

    <div class="flex items-baseline gap-2">
      <span class="truncate text-xs font-medium text-foreground">{{ title }}</span>
      <span v-if="duration" class="shrink-0 font-mono text-[10px] tabular-nums text-muted-foreground">
        {{ duration }}
      </span>
    </div>

    <p
      v-if="step.kind === 'thought' && step.content"
      class="mt-1 whitespace-pre-wrap text-[11px] leading-relaxed text-muted-foreground"
      :class="[clippable && !expanded ? 'line-clamp-3' : '', clippable ? 'cursor-pointer' : '']"
      @click="expanded = !expanded"
    >
      {{ step.content }}
    </p>

    <template v-if="argsText">
      <div class="mt-1 text-[10px] uppercase tracking-wide text-muted-foreground/70">
        {{ t('chat.trace.args') }}
      </div>
      <pre
        class="mt-0.5 max-h-32 overflow-auto rounded-md bg-background/80 p-2 font-mono text-[11px] leading-relaxed text-foreground/80"
      >{{ argsText }}</pre>
    </template>

    <template v-if="step.result">
      <div class="mt-1 text-[10px] uppercase tracking-wide text-muted-foreground/70">
        {{ t('chat.trace.result') }}
      </div>
      <pre
        class="mt-0.5 max-h-32 overflow-auto rounded-md bg-background/80 p-2 font-mono text-[11px] leading-relaxed text-foreground/80"
      >{{ step.result }}</pre>
    </template>
  </li>
</template>
