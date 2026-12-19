<script setup lang="ts">
import { computed, ref } from 'vue'
import type {
  MafStudyPlanDecisionDto,
  MafStudyPlanDecisionInput,
  MafStudyPlanProposalDto,
} from '../../contracts/maf'
import { CheckCircle2, GraduationCap, Play, XCircle } from 'lucide-vue-next'
import StudyKnowledgeMap from './StudyKnowledgeMap.vue'

const props = defineProps<{
  plan: MafStudyPlanProposalDto
  decision?: MafStudyPlanDecisionDto
  submitting?: boolean
}>()

const emit = defineEmits<{ decide: [input: MafStudyPlanDecisionInput] }>()

const skippedIds = ref<Set<string>>(new Set())
const startUnitId = ref<string>(props.plan.units[0]?.id ?? '')
const customInput = ref('')

const resolved = computed(() => Boolean(props.decision))

const previewUnits = computed(() =>
  props.plan.units.map((u) => ({
    ...u,
    mastery: skippedIds.value.has(u.id)
      ? ('skipped' as const)
      : u.id === startUnitId.value
        ? ('in_progress' as const)
        : ('not_started' as const),
  }))
)

function toggleUnit(unitId: string) {
  if (resolved.value || props.submitting) return
  const next = new Set(skippedIds.value)
  if (next.has(unitId)) {
    next.delete(unitId)
  } else {
    next.add(unitId)
    if (startUnitId.value === unitId) {
      const firstActive = props.plan.units.find((u) => !next.has(u.id))
      startUnitId.value = firstActive?.id ?? ''
    }
  }
  skippedIds.value = next
}

function chooseStart(unitId: string) {
  if (resolved.value || props.submitting) return
  if (skippedIds.value.has(unitId)) {
    const next = new Set(skippedIds.value)
    next.delete(unitId)
    skippedIds.value = next
  }
  startUnitId.value = unitId
}

function approve() {
  if (resolved.value || props.submitting) return
  emit('decide', {
    requestId: props.plan.requestId,
    approved: true,
    skippedUnitIds: [...skippedIds.value],
    startUnitId: startUnitId.value || null,
    customInput: customInput.value.trim() || null,
  })
}

function reject() {
  if (resolved.value || props.submitting) return
  emit('decide', {
    requestId: props.plan.requestId,
    approved: false,
    customInput: customInput.value.trim() || null,
  })
}
</script>

<template>
  <div class="my-2 space-y-3 rounded-xl border border-border bg-card p-3.5 shadow-2xs">
    <div class="flex items-start justify-between gap-2">
      <div class="flex items-center gap-2">
        <div class="flex size-7 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
          <GraduationCap class="size-4" />
        </div>
        <div class="min-w-0">
          <p class="text-[13px] font-semibold text-foreground">{{ plan.learningObjective }}</p>
          <p class="text-[11.5px] text-muted-foreground">{{ plan.summary }}</p>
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
        {{ decision.approved ? '已确认路线' : '已取消' }}
      </span>
    </div>

    <StudyKnowledgeMap
      :graph="plan.graph"
      :units="previewUnits"
      :active-unit-id="startUnitId"
      :interactive="!resolved && !submitting"
      @select-unit="chooseStart"
    />

    <div class="space-y-1.5">
      <div
        v-for="(unit, idx) in plan.units"
        :key="unit.id"
        class="flex items-start gap-2 rounded-lg border px-2.5 py-2 text-[12px] transition-colors"
        :class="
          skippedIds.has(unit.id)
            ? 'border-border/50 bg-muted/20 opacity-60'
            : startUnitId === unit.id
              ? 'border-primary/45 bg-primary/5'
              : 'border-border/70 bg-background/60'
        "
      >
        <input
          type="checkbox"
          :checked="!skippedIds.has(unit.id)"
          :disabled="resolved || submitting"
          class="mt-0.5 size-3.5 cursor-pointer accent-primary"
          @change="toggleUnit(unit.id)"
        />
        <div class="min-w-0 flex-1">
          <div class="flex flex-wrap items-center gap-1.5">
            <span class="font-medium text-foreground">{{ idx + 1 }}. {{ unit.concept }}</span>
            <span class="rounded bg-muted px-1.5 py-0.5 font-mono text-[10px] text-muted-foreground">
              {{ unit.presentationType }}
            </span>
          </div>
          <p v-if="unit.objective" class="mt-0.5 text-[11px] text-muted-foreground">{{ unit.objective }}</p>
        </div>
        <button
          v-if="!resolved && !skippedIds.has(unit.id)"
          type="button"
          :disabled="submitting"
          class="shrink-0 cursor-pointer rounded-md border px-2 py-0.5 text-[10.5px] transition-colors"
          :class="
            startUnitId === unit.id
              ? 'border-primary bg-primary text-primary-foreground'
              : 'border-border bg-card text-muted-foreground hover:border-primary/40 hover:text-foreground'
          "
          @click="chooseStart(unit.id)"
        >
          {{ startUnitId === unit.id ? '起点' : '从这开始' }}
        </button>
      </div>
    </div>

    <div v-if="!resolved" class="space-y-2 border-t border-border/60 pt-2.5">
      <p class="text-[11.5px] text-muted-foreground">{{ plan.question }}</p>
      <input
        v-model="customInput"
        type="text"
        :disabled="submitting"
        placeholder="可选：补充你的学习偏好（如：结合源码细节 / 重点讲并发边界）"
        class="w-full rounded-lg border border-input bg-background px-2.5 py-1.5 text-[12px] text-foreground outline-none placeholder:text-muted-foreground/60 focus:border-ring"
      />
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
          {{ submitting ? '正在开讲…' : '确认并开始学习' }}
        </button>
      </div>
    </div>
  </div>
</template>
