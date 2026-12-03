<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { NumberInput as ArkNumberInput } from '@ark-ui/vue/number-input'
import { ChevronDown, ChevronUp } from 'lucide-vue-next'
import { cn } from '../../../lib/utils'

interface Props {
  modelValue?: number
  min?: number
  max?: number
  step?: number
  disabled?: boolean
  invalid?: boolean
  placeholder?: string
  allowMouseWheel?: boolean
  class?: HTMLAttributes['class']
  inputClass?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  step: 1,
  disabled: false,
  invalid: false,
  allowMouseWheel: false,
})

const emit = defineEmits<{
  'update:modelValue': [value: number]
  commit: [value: number]
}>()

function handleValueChange(details: { valueAsNumber: number }) {
  if (Number.isFinite(details.valueAsNumber)) {
    emit('update:modelValue', details.valueAsNumber)
    emit('commit', details.valueAsNumber)
  }
}
</script>

<template>
  <ArkNumberInput.Root
    :model-value="props.modelValue === undefined ? '' : String(props.modelValue)"
    :min="props.min"
    :max="props.max"
    :step="props.step"
    :disabled="props.disabled"
    :invalid="props.invalid"
    :allow-mouse-wheel="props.allowMouseWheel"
    :class="
      cn(
        'inline-flex flex-col [--stepper-width:1.5rem] data-[disabled]:opacity-50 data-[disabled]:grayscale',
        props.class
      )
    "
    @value-change="handleValueChange"
  >
    <ArkNumberInput.Control class="relative isolate flex items-center">
      <ArkNumberInput.Input
        :placeholder="props.placeholder"
        :class="
          cn(
            'h-8 w-full rounded-md border border-border bg-card pl-2.5 pr-[calc(var(--stepper-width)+0.5rem)] text-right text-sm font-medium tabular-nums text-foreground outline-none transition-colors placeholder:text-muted-foreground focus-visible:z-[1] focus-visible:border-primary focus-visible:ring-1 focus-visible:ring-primary data-[invalid]:border-destructive data-[invalid]:focus-visible:border-destructive data-[invalid]:focus-visible:ring-destructive [&::-webkit-inner-spin-button]:appearance-none [&::-webkit-outer-spin-button]:appearance-none',
            props.inputClass
          )
        "
      />

      <div
        class="absolute top-px right-px bottom-px z-[1] flex w-[var(--stepper-width)] flex-col overflow-hidden rounded-r-[calc(0.375rem-1px)] border-l border-border"
      >
        <ArkNumberInput.IncrementTrigger
          class="inline-flex flex-1 cursor-pointer select-none items-center justify-center border-b border-border bg-transparent text-muted-foreground transition-colors hover:bg-muted/70 hover:text-foreground active:bg-muted focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring disabled:cursor-not-allowed disabled:text-border data-[disabled]:cursor-not-allowed data-[disabled]:text-border"
        >
          <ChevronUp class="size-3.5 shrink-0" />
        </ArkNumberInput.IncrementTrigger>
        <ArkNumberInput.DecrementTrigger
          class="inline-flex flex-1 cursor-pointer select-none items-center justify-center bg-transparent text-muted-foreground transition-colors hover:bg-muted/70 hover:text-foreground active:bg-muted focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring disabled:cursor-not-allowed disabled:text-border data-[disabled]:cursor-not-allowed data-[disabled]:text-border"
        >
          <ChevronDown class="size-3.5 shrink-0" />
        </ArkNumberInput.DecrementTrigger>
      </div>
    </ArkNumberInput.Control>
  </ArkNumberInput.Root>
</template>
