<script setup lang="ts">
import type { HTMLAttributes } from 'vue'
import { Accordion as ArkAccordion } from '@ark-ui/vue/accordion'
import { ChevronDown } from 'lucide-vue-next'
import { cn } from '../../../lib/utils'
import type { AccordionSection } from './types'

interface Props {
  items: readonly AccordionSection[]
  defaultValue?: string[]
  multiple?: boolean
  collapsible?: boolean
  orientation?: 'vertical' | 'horizontal'
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  defaultValue: () => [],
  multiple: true,
  collapsible: true,
  orientation: 'vertical',
})
</script>

<template>
  <ArkAccordion.Root
    :default-value="props.defaultValue"
    :multiple="props.multiple"
    :collapsible="props.collapsible"
    :orientation="props.orientation"
    :class="cn('space-y-2.5', props.class)"
  >
    <ArkAccordion.Item
      v-for="item in props.items"
      :key="item.value"
      :value="item.value"
      :disabled="item.disabled"
      class="overflow-hidden rounded-xl border border-border bg-card [overflow-anchor:none]"
    >
      <ArkAccordion.ItemTrigger
        class="group flex w-full cursor-pointer items-center justify-between gap-3 px-4 py-3 text-left transition-colors hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:cursor-not-allowed disabled:opacity-50"
      >
        <div class="min-w-0 flex-1">
          <div class="flex items-center gap-2">
            <span class="truncate text-sm font-medium text-foreground">{{ item.title }}</span>
            <span
              v-if="item.badge !== undefined"
              class="inline-flex h-5 min-w-5 items-center justify-center rounded-full bg-secondary px-1.5 font-mono text-[11px] font-medium text-secondary-foreground"
            >
              {{ item.badge }}
            </span>
          </div>
          <p v-if="item.description" class="mt-0.5 truncate text-xs text-muted-foreground">
            {{ item.description }}
          </p>
        </div>
        <ArkAccordion.ItemIndicator
          class="inline-flex shrink-0 items-center justify-center text-muted-foreground"
        >
          <ChevronDown class="size-4" />
        </ArkAccordion.ItemIndicator>
      </ArkAccordion.ItemTrigger>

      <!-- padding 放在内层 body，确保折叠到 height: 0 时完全平滑无跳动 -->
      <ArkAccordion.ItemContent class="border-t border-border/70 bg-background/40">
        <div class="px-4 py-3">
          <slot :name="item.value" :item="item">
            <slot name="item" :item="item" />
          </slot>
        </div>
      </ArkAccordion.ItemContent>
    </ArkAccordion.Item>
  </ArkAccordion.Root>
</template>
