<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { Check, CheckCircle2, ListChecks, MessageSquarePlus, Play, X, XCircle } from 'lucide-vue-next'
import type { PlanApprovalDecision, PlanApprovalProposal } from './types'

const CUSTOM_OPTION_ID = '__custom__'

const props = withDefaults(
  defineProps<{
    plan: PlanApprovalProposal
    decision?: PlanApprovalDecision | null
    submitting?: boolean
    compact?: boolean
  }>(),
  {
    decision: null,
    submitting: false,
    compact: false,
  }
)

const emit = defineEmits<{
  decide: [decision: PlanApprovalDecision]
}>()

function resolveDefaultOptionId(plan: PlanApprovalProposal): string {
  const recommended = plan.options.find((opt) => opt.recommended)
  return recommended?.id ?? plan.options[0]?.id ?? CUSTOM_OPTION_ID
}

const selectedId = ref<string>(resolveDefaultOptionId(props.plan))
const customText = ref('')
const showSupplementalBox = ref(false)
const customInputRef = ref<HTMLTextAreaElement | null>(null)

watch(
  () => props.plan.requestId,
  () => {
    selectedId.value = resolveDefaultOptionId(props.plan)
    customText.value = ''
    showSupplementalBox.value = false
  }
)

const isCustomSelected = computed(() => selectedId.value === CUSTOM_OPTION_ID)
const shouldShowTextarea = computed(() => isCustomSelected.value || showSupplementalBox.value)

const canApprove = computed(() => {
  if (props.submitting || props.decision) return false
  if (isCustomSelected.value) {
    return customText.value.trim().length > 0
  }
  return true
})

function selectCustomOption() {
  selectedId.value = CUSTOM_OPTION_ID
  void nextTick(() => {
    customInputRef.value?.focus()
  })
}

function toggleSupplemental() {
  showSupplementalBox.value = !showSupplementalBox.value
  if (showSupplementalBox.value) {
    void nextTick(() => {
      customInputRef.value?.focus()
    })
  }
}

function submitDecision(approved: boolean) {
  if (props.submitting || props.decision) return
  if (approved && !canApprove.value) return

  const picked = props.plan.options.find((opt) => opt.id === selectedId.value)
  const label = isCustomSelected.value ? '自定义执行方案' : (picked?.label ?? null)

  emit('decide', {
    approved,
    selectedOptionId: approved ? selectedId.value : null,
    selectedOptionLabel: approved ? label : null,
    customInput: customText.value.trim() || null,
  })
}
</script>

<template>
  <div
    class="my-2 overflow-hidden rounded-xl border border-primary/30 bg-card text-foreground shadow-xs"
    :class="props.compact ? 'text-xs' : 'text-[12.5px]'"
  >
    <!-- 顶部标题栏 + 状态徽章 -->
    <div class="flex items-center justify-between gap-2 border-b border-border/70 bg-muted/40 px-3 py-2">
      <div class="flex min-w-0 items-center gap-1.5">
        <ListChecks class="size-4 shrink-0 text-primary" />
        <span class="shrink-0 rounded bg-accent px-1.5 py-0.5 font-mono text-[10.5px] font-medium text-primary">
          PLAN
        </span>
        <span class="truncate font-semibold text-foreground" :title="props.plan.title">
          {{ props.plan.title }}
        </span>
      </div>

      <span
        v-if="!props.decision"
        class="shrink-0 rounded-full bg-primary/12 px-2 py-0.5 text-[10.5px] font-medium text-primary"
      >
        等待确认
      </span>
      <span
        v-else-if="props.decision.approved"
        class="inline-flex shrink-0 items-center gap-1 rounded-full bg-accent px-2 py-0.5 text-[10.5px] font-medium text-primary"
      >
        <CheckCircle2 class="size-3" />
        已批准
      </span>
      <span
        v-else
        class="inline-flex shrink-0 items-center gap-1 rounded-full bg-muted px-2 py-0.5 text-[10.5px] font-medium text-muted-foreground"
      >
        <XCircle class="size-3" />
        已取消
      </span>
    </div>

    <!-- 计划摘要与步骤清单 -->
    <div class="space-y-2.5 p-3">
      <p v-if="props.plan.summary" class="leading-relaxed text-muted-foreground">
        {{ props.plan.summary }}
      </p>

      <div v-if="props.plan.steps.length > 0" class="space-y-1.5 rounded-lg border border-border/70 bg-muted/25 p-2.5">
        <div
          v-for="(step, idx) in props.plan.steps"
          :key="step.id || idx"
          class="flex items-start gap-2"
        >
          <span
            class="mt-0.5 flex size-4 shrink-0 items-center justify-center rounded-full bg-accent font-mono text-[10px] font-semibold text-primary"
          >
            {{ idx + 1 }}
          </span>
          <div class="min-w-0 flex-1">
            <div class="font-medium text-foreground">{{ step.title }}</div>
            <div v-if="step.description" class="text-[11.5px] leading-snug text-muted-foreground">
              {{ step.description }}
            </div>
          </div>
        </div>
      </div>

      <!-- 待人工确认态（预设选项 + Additional 自定义选项 / 补充输入） -->
      <div v-if="!props.decision" class="space-y-2 pt-1">
        <div class="flex items-center justify-between gap-2">
          <span class="text-xs font-medium text-foreground">
            {{ props.plan.question || '请选择执行方案：' }}
          </span>
          <button
            v-if="!isCustomSelected"
            type="button"
            class="inline-flex shrink-0 cursor-pointer items-center gap-1 text-[11px] font-medium text-primary hover:underline"
            @click="toggleSupplemental"
          >
            <MessageSquarePlus class="size-3" />
            <span>{{ showSupplementalBox ? '收起补充说明' : '附加自定义说明' }}</span>
          </button>
        </div>

        <div class="space-y-1.5">
          <!-- 模型提供的预设选项 -->
          <button
            v-for="opt in props.plan.options"
            :key="opt.id"
            type="button"
            :disabled="props.submitting"
            class="flex w-full cursor-pointer items-start gap-2 rounded-lg border p-2 text-left transition-colors disabled:opacity-50"
            :class="
              selectedId === opt.id
                ? 'border-primary bg-accent/45 ring-1 ring-primary/20'
                : 'border-border bg-card hover:bg-muted/35'
            "
            @click="selectedId = opt.id"
          >
            <span
              class="mt-0.5 flex size-4 shrink-0 items-center justify-center rounded-full border"
              :class="selectedId === opt.id ? 'border-primary bg-primary text-primary-foreground' : 'border-border'"
            >
              <Check v-if="selectedId === opt.id" class="size-2.5" />
            </span>
            <div class="min-w-0 flex-1">
              <div class="flex flex-wrap items-center gap-1.5">
                <span class="font-medium text-foreground">{{ opt.label }}</span>
                <span
                  v-if="opt.recommended"
                  class="rounded-full bg-primary/12 px-1.5 py-0.2 text-[10px] font-medium text-primary"
                >
                  推荐
                </span>
              </div>
              <p v-if="opt.description" class="mt-0.5 text-[11px] leading-snug text-muted-foreground">
                {{ opt.description }}
              </p>
            </div>
          </button>

          <!-- Additional 自定义选项 -->
          <button
            type="button"
            :disabled="props.submitting"
            class="flex w-full cursor-pointer items-start gap-2 rounded-lg border p-2 text-left transition-colors disabled:opacity-50"
            :class="
              isCustomSelected
                ? 'border-primary bg-accent/45 ring-1 ring-primary/20'
                : 'border-dashed border-border bg-card hover:border-primary/50 hover:bg-muted/35'
            "
            @click="selectCustomOption"
          >
            <span
              class="mt-0.5 flex size-4 shrink-0 items-center justify-center rounded-full border"
              :class="isCustomSelected ? 'border-primary bg-primary text-primary-foreground' : 'border-border'"
            >
              <Check v-if="isCustomSelected" class="size-2.5" />
            </span>
            <div class="min-w-0 flex-1">
              <div class="font-medium text-foreground">其他 / 自定义方案 (Additional)</div>
              <p class="mt-0.5 text-[11px] leading-snug text-muted-foreground">
                不采用以上预设，按下方输入的自定义要求或调整后的步骤执行
              </p>
            </div>
          </button>
        </div>

        <!-- 自定义指令 / 补充要求输入框 -->
        <div v-if="shouldShowTextarea" class="space-y-1 pt-0.5">
          <label class="block text-[11px] font-medium text-muted-foreground">
            {{ isCustomSelected ? '输入自定义执行方案（必填）：' : '附加补充要求（选填，将与所选方案合并执行）：' }}
          </label>
          <textarea
            ref="customInputRef"
            v-model="customText"
            rows="2"
            :disabled="props.submitting"
            placeholder="例如：保留现有接口兼容、额外补充边界校验或调整某一步的实现方式..."
            class="w-full resize-none rounded-lg border border-border bg-background px-2.5 py-1.5 text-xs leading-relaxed text-foreground outline-none transition-colors focus:border-primary"
          />
        </div>

        <!-- 操作按钮栏 -->
        <div class="flex items-center justify-end gap-2 pt-1">
          <button
            type="button"
            :disabled="props.submitting"
            class="inline-flex h-7 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2.5 text-xs font-medium text-muted-foreground transition-colors hover:bg-muted hover:text-foreground disabled:opacity-50"
            @click="submitDecision(false)"
          >
            <X class="size-3.5" />
            <span>取消计划</span>
          </button>
          <button
            type="button"
            :disabled="!canApprove"
            class="inline-flex h-7 cursor-pointer items-center gap-1 rounded-md bg-primary px-3 text-xs font-medium text-primary-foreground transition-colors hover:bg-primary/90 disabled:pointer-events-none disabled:opacity-45"
            @click="submitDecision(true)"
          >
            <Play class="size-3 fill-current" />
            <span>批准并执行</span>
          </button>
        </div>
      </div>

      <!-- 已确认摘要态 -->
      <div
        v-else
        class="space-y-1 rounded-lg border border-border/70 bg-muted/35 px-2.5 py-2 text-[11.5px]"
      >
        <div v-if="props.decision.approved" class="font-medium text-foreground">
          已选方案：{{ props.decision.selectedOptionLabel || '默认推荐方案' }}
        </div>
        <div v-else class="font-medium text-muted-foreground">已取消本次计划执行</div>
        <div v-if="props.decision.customInput" class="text-muted-foreground">
          附加自定义说明：{{ props.decision.customInput }}
        </div>
      </div>
    </div>
  </div>
</template>
