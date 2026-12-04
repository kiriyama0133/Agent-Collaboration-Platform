<script setup lang="ts">
import { ref } from 'vue'

interface Props {
  label?: string
  suffix?: string
  modelValue: number
  min?: number
  max?: number
  step?: number
  disabled?: boolean
}

const props = withDefaults(defineProps<Props>(), {
  step: 1,
  disabled: false,
})

const emit = defineEmits<{
  'update:modelValue': [value: number]
}>()

const scrubbing = ref(false)
let scrubStartX = 0
let scrubStartValue = 0

function clamp(value: number): number {
  let next = value
  if (props.min !== undefined) next = Math.max(props.min, next)
  if (props.max !== undefined) next = Math.min(props.max, next)
  return Number(next.toFixed(2))
}

function onInput(event: Event) {
  const raw = (event.target as HTMLInputElement).value
  const parsed = Number.parseFloat(raw)
  if (Number.isNaN(parsed)) return
  emit('update:modelValue', clamp(parsed))
}

function onLabelPointerDown(event: PointerEvent) {
  if (props.disabled) return
  scrubbing.value = true
  scrubStartX = event.clientX
  scrubStartValue = props.modelValue
  ;(event.currentTarget as Element | null)?.setPointerCapture?.(event.pointerId)
}

function onLabelPointerMove(event: PointerEvent) {
  if (!scrubbing.value) return
  const delta = Math.round((event.clientX - scrubStartX) / 2) * props.step
  emit('update:modelValue', clamp(scrubStartValue + delta))
}

function onLabelPointerUp() {
  scrubbing.value = false
}
</script>

<template>
  <div
    class="group flex h-7 min-w-0 items-center gap-1 rounded-md border border-transparent bg-muted/60 px-2 text-[11.5px] transition-colors hover:border-border/80 focus-within:border-primary/70 focus-within:bg-background"
    :class="props.disabled ? 'pointer-events-none opacity-45' : ''"
  >
    <span
      v-if="props.label"
      class="shrink-0 cursor-ew-resize select-none font-mono text-[10.5px] font-medium text-muted-foreground/80 group-hover:text-muted-foreground"
      @pointerdown="onLabelPointerDown"
      @pointermove="onLabelPointerMove"
      @pointerup="onLabelPointerUp"
      @pointercancel="onLabelPointerUp"
    >
      {{ props.label }}
    </span>

    <input
      type="number"
      :value="props.modelValue"
      :min="props.min"
      :max="props.max"
      :step="props.step"
      :disabled="props.disabled"
      class="w-full min-w-0 appearance-none bg-transparent font-mono text-[11.5px] text-foreground tabular-nums outline-none [&::-webkit-inner-spin-button]:appearance-none [&::-webkit-outer-spin-button]:appearance-none"
      @change="onInput"
    />

    <span v-if="props.suffix" class="shrink-0 select-none text-[10.5px] text-muted-foreground/70">
      {{ props.suffix }}
    </span>
  </div>
</template>
