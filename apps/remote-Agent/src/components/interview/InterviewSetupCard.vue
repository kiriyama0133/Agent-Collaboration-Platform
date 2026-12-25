<script setup lang="ts">
import { computed, ref } from 'vue'
import type {
  MafInterviewMixMode,
  MafInterviewSetupDecisionDto,
  MafInterviewSetupDecisionInput,
  MafInterviewSetupProposalDto,
} from '../../contracts/maf'
import { CheckCircle2, ClipboardCheck, Database, Play, XCircle } from 'lucide-vue-next'

const props = defineProps<{
  setup: MafInterviewSetupProposalDto
  decision?: MafInterviewSetupDecisionDto
  submitting?: boolean
}>()

const emit = defineEmits<{ decide: [input: MafInterviewSetupDecisionInput] }>()

const questionCount = ref<number>(Math.max(1, Math.min(15, props.setup.recommendedCount || 5)))
const mixMode = ref<MafInterviewMixMode>(props.setup.recommendedMixMode ?? 'mixed')
const customInput = ref('')

const resolved = computed(() => Boolean(props.decision))

const quickCounts = [3, 5, 8, 10] as const

const mixOptions: ReadonlyArray<{ value: MafInterviewMixMode; label: string; desc: string }> = [
  { value: 'mixed', label: '综合混合', desc: '原理问答与手写编码结合' },
  { value: 'coding', label: '偏手写编码', desc: '以工作区 TypeScript 实操为主' },
  { value: 'theory', label: '纯原理问答', desc: '聚焦概念机制与深度追问' },
]

function clampCount(raw: number) {
  if (!Number.isFinite(raw)) return
  questionCount.value = Math.max(1, Math.min(15, Math.round(raw)))
}

function onCountInput(event: Event) {
  const value = Number((event.target as HTMLInputElement).value)
  clampCount(value)
}

function approve() {
  if (resolved.value || props.submitting) return
  emit('decide', {
    requestId: props.setup.requestId,
    approved: true,
    questionCount: Math.max(1, Math.min(15, Math.round(questionCount.value))),
    mixMode: mixMode.value,
    customInput: customInput.value.trim() || null,
  })
}

function reject() {
  if (resolved.value || props.submitting) return
  emit('decide', {
    requestId: props.setup.requestId,
    approved: false,
    questionCount: questionCount.value,
    mixMode: mixMode.value,
    customInput: customInput.value.trim() || null,
  })
}
</script>

<template>
  <div class="my-2 space-y-3 rounded-xl border border-border bg-card p-3.5 shadow-2xs">
    <div class="flex items-start justify-between gap-2">
      <div class="flex items-center gap-2">
        <div class="flex size-7 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
          <ClipboardCheck class="size-4" />
        </div>
        <div class="min-w-0">
          <p class="text-[13px] font-semibold text-foreground">{{ setup.title }}</p>
          <p class="text-[11.5px] text-muted-foreground">{{ setup.summary }}</p>
        </div>
      </div>

      <span
        v-if="decision"
        class="inline-flex shrink-0 items-center gap-1 rounded-full px-2 py-0.5 text-[10.5px] font-medium"
        :class="
          decision.approved
            ? 'bg-emerald-500/12 text-emerald-700 dark:text-emerald-300'
            : 'bg-muted text-muted-foreground'
        "
      >
        <CheckCircle2 v-if="decision.approved" class="size-3" />
        <XCircle v-else class="size-3" />
        {{ decision.approved ? `已开始 · ${decision.questionCount} 题` : '已取消' }}
      </span>
      <span
        v-else
        class="inline-flex shrink-0 items-center gap-1 rounded-full px-2 py-0.5 text-[10.5px] font-medium"
        :class="
          setup.ragAvailable
            ? 'bg-primary/10 text-primary'
            : 'bg-muted text-muted-foreground'
        "
      >
        <Database class="size-3" />
        {{ setup.ragAvailable ? '已接入知识库' : '通用题库模式' }}
      </span>
    </div>

    <div v-if="setup.suggestedTopics.length > 0" class="flex flex-wrap gap-1.5">
      <span
        v-for="topic in setup.suggestedTopics"
        :key="topic"
        class="rounded-full border border-border/80 bg-muted/40 px-2 py-0.5 text-[11px] text-muted-foreground"
      >
        {{ topic }}
      </span>
    </div>

    <div v-if="!resolved" class="space-y-3 border-t border-border/60 pt-2.5">
      <!-- 抽题数量 -->
      <div class="space-y-1.5">
        <div class="flex items-center justify-between gap-2">
          <span class="text-[11.5px] font-medium text-foreground">抽选题目数量</span>
          <div class="flex items-center gap-1.5">
            <button
              v-for="count in quickCounts"
              :key="count"
              type="button"
              :disabled="submitting"
              class="h-6 cursor-pointer rounded-md border px-2 text-[11px] tabular-nums transition-colors disabled:opacity-45"
              :class="
                questionCount === count
                  ? 'border-primary bg-primary/10 font-medium text-primary'
                  : 'border-border bg-background text-muted-foreground hover:border-primary/40 hover:text-foreground'
              "
              @click="questionCount = count"
            >
              {{ count }} 题
            </button>
            <input
              :value="questionCount"
              type="number"
              min="1"
              max="15"
              :disabled="submitting"
              aria-label="自定义抽题数量"
              class="h-6 w-14 rounded-md border border-input bg-background px-2 text-center text-[11.5px] tabular-nums text-foreground outline-none focus:border-ring"
              @change="onCountInput"
            />
          </div>
        </div>
      </div>

      <!-- 题型配比 -->
      <div class="space-y-1.5">
        <span class="text-[11.5px] font-medium text-foreground">题型配比</span>
        <div class="grid grid-cols-3 gap-1.5">
          <button
            v-for="opt in mixOptions"
            :key="opt.value"
            type="button"
            :disabled="submitting"
            class="cursor-pointer rounded-lg border px-2.5 py-1.5 text-start transition-colors disabled:opacity-45"
            :class="
              mixMode === opt.value
                ? 'border-primary bg-primary/8 text-foreground'
                : 'border-border/80 bg-background/60 text-muted-foreground hover:border-primary/35 hover:text-foreground'
            "
            @click="mixMode = opt.value"
          >
            <div class="text-[11.5px] font-medium">{{ opt.label }}</div>
            <div class="mt-0.5 text-[10px] opacity-80">{{ opt.desc }}</div>
          </button>
        </div>
      </div>

      <!-- 自定义聚焦方向 -->
      <div class="space-y-1.5">
        <p class="text-[11.5px] text-muted-foreground">{{ setup.question }}</p>
        <input
          v-model="customInput"
          type="text"
          :disabled="submitting"
          placeholder="可选：限定考察方向（例如：只考浏览器渲染与 Promise 手写 / 偏高级前端）"
          class="w-full rounded-lg border border-input bg-background px-2.5 py-1.5 text-[12px] text-foreground outline-none placeholder:text-muted-foreground/60 focus:border-ring"
        />
      </div>

      <div class="flex items-center justify-end gap-2">
        <button
          type="button"
          :disabled="submitting"
          class="h-7 cursor-pointer rounded-md border border-border px-2.5 text-[11.5px] text-muted-foreground hover:bg-accent hover:text-foreground disabled:opacity-50"
          @click="reject"
        >
          取消
        </button>
        <button
          type="button"
          :disabled="submitting"
          class="inline-flex h-7 cursor-pointer items-center gap-1 rounded-md bg-primary px-3 text-[11.5px] font-medium text-primary-foreground hover:bg-primary/90 disabled:opacity-50"
          @click="approve"
        >
          <Play class="size-3" />
          {{ submitting ? '正在出题…' : '开始面试' }}
        </button>
      </div>
    </div>
  </div>
</template>
