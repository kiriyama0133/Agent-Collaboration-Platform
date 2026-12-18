<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { useI18n } from '@agent/locales'
import { AlertCircle, Check, ChevronDown, LoaderCircle } from 'lucide-vue-next'
import AgentStepRow from './AgentStepRow.vue'
import type { AgentPhase, AgentStep } from './types'

const props = defineProps<{
  steps: AgentStep[]
  phase: AgentPhase
  startedAt: number
  durationMs?: number
  theme?: 'light' | 'dark'
}>()

const { t } = useI18n()

const isRunning = computed(() => props.phase !== 'finished' && props.phase !== 'error')
// 运行期间始终可见，否则纯文本回答会「一片安静」；收尾后只有攒下步骤才留痕
const visible = computed(() => props.steps.length > 0 || isRunning.value)

const open = ref(true)
const userToggled = ref(false)

// 计时只在跑的时候走，收尾后冻结在 durationMs 上
const now = ref(Date.now())
let timer: ReturnType<typeof setInterval> | undefined

function stopTicker() {
  if (timer !== undefined) {
    clearInterval(timer)
    timer = undefined
  }
}

watch(
  isRunning,
  (running) => {
    stopTicker()
    now.value = Date.now()
    if (running) {
      // 500ms 刷新一次计时即可，避免 100ms 高频触发整棵 Trace VNode diff
      timer = setInterval(() => {
        now.value = Date.now()
      }, 500)
    }
  },
  { immediate: true }
)

onBeforeUnmount(stopTicker)

const elapsedSeconds = computed(() => {
  const elapsed = props.durationMs ?? Math.max(0, now.value - props.startedAt)
  return (elapsed / 1000).toFixed(1)
})

// 历史消息没有总耗时（只有当时记下的单步耗时），这时不显示秒数，避免算出离谱的时长
const showElapsed = computed(() => isRunning.value || props.durationMs !== undefined)

const runningTool = computed(() => {
  for (let index = props.steps.length - 1; index >= 0; index -= 1) {
    const step = props.steps[index]
    if (step.kind === 'tool' && step.status === 'running') return step.toolName
  }
  return undefined
})

const label = computed(() => {
  switch (props.phase) {
    case 'thinking':
      return t('chat.trace.thinking')
    case 'generating':
      return t('chat.trace.generating')
    case 'tool_running':
      return t('chat.trace.toolRunning', { name: runningTool.value ?? t('chat.trace.tool') })
    case 'error':
      return t('chat.trace.failed')
    default:
      if (!showElapsed.value) return t('chat.trace.finishedSteps', { steps: props.steps.length })
      return props.steps.length > 0
        ? t('chat.trace.finished', { steps: props.steps.length, seconds: elapsedSeconds.value })
        : t('chat.trace.completed', { seconds: elapsedSeconds.value })
  }
})

// 跑完自动收起，全程没动过手才收，避免抢走用户已经展开的内容。
// 改过文件的不收：diff 就藏在里面，收起来等于把结果藏了。
watch(
  () => props.phase,
  (phase) => {
    const touchedFiles = props.steps.some((step) => step.change)
    if (phase === 'finished' && !userToggled.value && !touchedFiles) open.value = false
  }
)

function toggle() {
  userToggled.value = true
  open.value = !open.value
}
</script>

<template>
  <div v-if="visible" class="mb-2.5 overflow-hidden rounded-lg border border-border bg-muted/30 [contain:layout_style]">
    <button
      type="button"
      data-agent-trace-toggle
      class="flex w-full cursor-pointer items-center gap-2 px-2.5 py-1.5 text-left text-xs text-muted-foreground transition-colors hover:bg-muted/60"
      :aria-expanded="open"
      @click="toggle"
    >
      <LoaderCircle v-if="isRunning" class="size-3.5 shrink-0 animate-spin text-primary" />
      <AlertCircle v-else-if="phase === 'error'" class="size-3.5 shrink-0 text-destructive" />
      <Check v-else class="size-3.5 shrink-0 text-emerald-600" />

      <span class="min-w-0 flex-1 truncate">{{ label }}</span>
      <span v-if="showElapsed" class="shrink-0 font-mono text-[11px] tabular-nums opacity-70">
        {{ elapsedSeconds }}s
      </span>
      <ChevronDown class="size-3.5 shrink-0 transition-transform duration-150" :class="open ? 'rotate-180' : ''" />
    </button>

    <!-- 禁用 scrollHeight 逐帧高度过渡与 TransitionGroup FLIP 位移动画：
         在虚拟列表中逐帧改高度会连续触发 15+ 帧 ResizeObserver 整表重排，即时开合 + contain:content 零掉帧 -->
    <div v-if="open && steps.length > 0" class="border-t border-border/60">
      <div class="max-h-80 overflow-y-auto px-2.5 py-2 [contain:content]">
        <ol class="relative space-y-2.5">
          <AgentStepRow v-for="step in steps" :key="step.id" :step="step" :theme="theme" />
        </ol>
      </div>
    </div>
  </div>
</template>
