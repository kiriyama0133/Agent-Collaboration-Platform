<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { ark } from '@ark-ui/vue/factory'
import { cn } from '../../../lib/utils'
import { type ButtonVariants, buttonVariants } from './variants'

interface Props {
  variant?: ButtonVariants['variant']
  size?: ButtonVariants['size']
  class?: HTMLAttributes['class']
  asChild?: boolean
  disabled?: boolean
  type?: 'button' | 'submit' | 'reset'
}

const props = withDefaults(defineProps<Props>(), {
  variant: 'default',
  size: 'default',
  type: 'button',
  asChild: false,
})
</script>

<template>
  <ark.button
    :type="props.type"
    :disabled="props.disabled"
    :as-child="props.asChild"
    :class="cn(buttonVariants({ variant: props.variant, size: props.size }), props.class)"
  >
    <slot />
  </ark.button>
</template>
