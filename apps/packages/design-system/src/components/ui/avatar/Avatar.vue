<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { Avatar as ArkAvatar } from '@ark-ui/vue/avatar'
import { cn } from '../../../lib/utils'

interface Props {
  src?: string
  alt?: string
  fallback?: string
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  alt: 'Avatar',
  fallback: 'AI',
})
</script>

<template>
  <ArkAvatar.Root
    :class="cn('relative flex h-9 w-9 shrink-0 overflow-hidden rounded-full border border-border bg-muted', props.class)"
  >
    <ArkAvatar.Fallback
      class="flex h-full w-full items-center justify-center rounded-full bg-muted text-xs font-medium text-muted-foreground"
    >
      <slot name="fallback">{{ props.fallback }}</slot>
    </ArkAvatar.Fallback>
    <ArkAvatar.Image
      v-if="props.src"
      :src="props.src"
      :alt="props.alt"
      class="aspect-square h-full w-full object-cover"
    />
  </ArkAvatar.Root>
</template>
