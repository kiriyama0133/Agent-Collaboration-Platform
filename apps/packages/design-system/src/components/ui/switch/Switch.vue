<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { Switch as ArkSwitch } from '@ark-ui/vue/switch'
import { cn } from '../../../lib/utils'

interface Props {
  modelValue?: boolean
  disabled?: boolean
  ariaLabel?: string
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  modelValue: false,
  disabled: false,
})

const emit = defineEmits<{
  'update:modelValue': [value: boolean]
}>()

function handleCheckedChange(details: { checked: boolean }) {
  emit('update:modelValue', details.checked)
}
</script>

<template>
  <ArkSwitch.Root
    :checked="props.modelValue"
    :disabled="props.disabled"
    :class="
      cn(
        'inline-flex cursor-pointer items-center gap-2 select-none data-[disabled]:cursor-not-allowed data-[disabled]:opacity-50',
        props.class
      )
    "
    @checked-change="handleCheckedChange"
  >
    <ArkSwitch.Control
      class="relative inline-flex h-5 w-9 shrink-0 items-center rounded-full border border-transparent bg-input transition-colors duration-200 data-[state=checked]:bg-primary focus-visible:ring-2 focus-visible:ring-ring"
    >
      <ArkSwitch.Thumb
        class="pointer-events-none block size-4 translate-x-0.5 rounded-full bg-background shadow-xs transition-transform duration-200 data-[state=checked]:translate-x-4 data-[state=checked]:bg-primary-foreground"
      />
    </ArkSwitch.Control>
    <ArkSwitch.Label v-if="$slots.default" class="text-xs text-muted-foreground">
      <slot />
    </ArkSwitch.Label>
    <ArkSwitch.HiddenInput :aria-label="props.ariaLabel" />
  </ArkSwitch.Root>
</template>
