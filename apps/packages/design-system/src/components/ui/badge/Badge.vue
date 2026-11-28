<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { ark } from '@ark-ui/vue/factory'
import { cn } from '../../../lib/utils'
import { type BadgeVariants, badgeVariants } from './variants'

interface Props {
  variant?: BadgeVariants['variant']
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  variant: 'default',
})
</script>

<template>
  <ark.span :class="cn(badgeVariants({ variant: props.variant }), props.class)">
    <slot />
  </ark.span>
</template>
