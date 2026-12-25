<script setup lang="ts">
import { computed } from 'vue'
import type { MafInterviewStateDto } from '../../contracts/maf'
import {
  CheckCircle2,
  ClipboardCheck,
  Code2,
  FileCode2,
  Flag,
  Lightbulb,
  SkipForward,
} from 'lucide-vue-next'

const props = defineProps<{
  state: MafInterviewStateDto
  disabled?: boolean
}>()

const emit = defineEmits<{
  action: [tag: 'submit_code' | 'hint' | 'skip' | 'finish', displayPrompt: string]
  openFile: [filePath: string]
}>()

const currentQuestion = computed(
  () => props.state.questions[props.state.currentIndex] ?? null
)

const total = computed(() => props.state.questions.length || props.state.questionCount)
const currentNumber = computed(() => Math.min(props.state.currentIndex + 1, Math.max(total.value, 1)))
const answeredCount = computed(
  () => props.state.questions.filter((q) => q.status === 'answered' || q.status === 'skipped').length
)

const isCoding = computed(() => currentQuestion.value?.type === 'coding')
const filePath = computed(() => currentQuestion.value?.filePath ?? null)
const fileBaseName = computed(() => {
  const path = filePath.value
  if (!path) return ''
  const idx = path.lastIndexOf('/')
  return idx >= 0 ? path.slice(idx + 1) : path
})

function openCurrentFile() {
  if (!filePath.value) return
  emit('openFile', filePath.value)
}
</script>

<template>
  <div
    class="flex shrink-0 flex-wrap items-center gap-1.5 border-t border-border/60 bg-muted/20 px-3 py-1.5"
  >
    <div class="flex min-w-0 items-center gap-1.5">
      <ClipboardCheck class="size-3.5 shrink-0 text-primary" />
      <span class="shrink-0 rounded-full bg-primary/10 px-1.5 py-0.5 font-mono text-[10px] font-medium text-primary tabular-nums">
        第 {{ currentNumber }}/{{ total }} 题
      </span>
      <span
        v-if="currentQuestion"
        class="shrink-0 rounded bg-muted px-1.5 py-0.5 text-[10px] text-muted-foreground"
      >
        {{ isCoding ? '手写编码' : '原理问答' }}
      </span>
      <span
        v-if="currentQuestion"
        class="max-w-[160px] truncate text-[11px] font-medium text-foreground"
        :title="currentQuestion.title"
      >
        {{ currentQuestion.title }}
      </span>
      <button
        v-if="filePath"
        type="button"
        class="inline-flex max-w-[170px] cursor-pointer items-center gap-1 rounded-md border border-primary/35 bg-primary/8 px-1.5 py-0.5 font-mono text-[10.5px] text-primary transition-colors hover:bg-primary/15"
        :title="`在编辑器中打开 ${filePath}`"
        @click="openCurrentFile"
      >
        <FileCode2 class="size-3 shrink-0" />
        <span class="truncate">{{ fileBaseName }}</span>
      </button>
      <span
        v-if="answeredCount > 0"
        class="hidden items-center gap-0.5 text-[10px] text-muted-foreground sm:inline-flex"
      >
        <CheckCircle2 class="size-2.5 text-emerald-600 dark:text-emerald-400" />
        已完成 {{ answeredCount }}
      </span>
    </div>

    <div class="ms-auto flex flex-wrap items-center gap-1">
      <button
        v-if="isCoding"
        type="button"
        :disabled="disabled"
        class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md bg-primary px-2.5 text-[10.5px] font-medium text-primary-foreground transition-colors hover:bg-primary/90 disabled:opacity-45"
        @click="emit('action', 'submit_code', '我已写完代码，请读取并评审')"
      >
        <Code2 class="size-3" />
        <span>提交代码评审</span>
      </button>
      <button
        type="button"
        :disabled="disabled"
        class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-foreground/85 transition-colors hover:border-primary/40 hover:text-primary disabled:opacity-45"
        @click="emit('action', 'hint', '给点提示')"
      >
        <Lightbulb class="size-3" />
        <span>给点提示</span>
      </button>
      <button
        type="button"
        :disabled="disabled"
        class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-foreground/85 transition-colors hover:border-primary/40 hover:text-primary disabled:opacity-45"
        @click="emit('action', 'skip', '跳过本题，进入下一题')"
      >
        <SkipForward class="size-3" />
        <span>跳过本题</span>
      </button>
      <button
        type="button"
        :disabled="disabled"
        class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-muted-foreground transition-colors hover:border-primary/40 hover:text-foreground disabled:opacity-45"
        @click="emit('action', 'finish', '提前交卷并生成面试总结')"
      >
        <Flag class="size-3" />
        <span>提前交卷</span>
      </button>
    </div>
  </div>
</template>
