<script setup lang="ts">
import { computed, ref, type HTMLAttributes } from 'vue'
import { Tabs as ArkTabs, type TabsValueChangeDetails } from '@ark-ui/vue/tabs'
import { cn } from '../../../lib/utils'
import type { TabItem } from './types'

interface Props {
  items: TabItem[]
  /** 非受控时的初始选中项，缺省取第一项 */
  defaultValue?: string
  /** line：底部下滑线；pill：胶囊底 */
  variant?: 'line' | 'pill'
  fullWidth?: boolean
  class?: HTMLAttributes['class']
  listClass?: HTMLAttributes['class']
  contentClass?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  variant: 'line',
  fullWidth: false,
})

const model = defineModel<string>()
const fallback = ref(props.defaultValue ?? props.items[0]?.value ?? '')
const active = computed(() => model.value ?? fallback.value)

const listClass = computed(() =>
  props.variant === 'pill'
    ? 'inline-flex items-center gap-1 rounded-lg bg-muted p-1'
    : 'flex items-center gap-1 border-b border-border'
)

const triggerClass = computed(() =>
  props.variant === 'pill'
    ? 'h-8 cursor-pointer rounded-md px-3 text-muted-foreground outline-none transition-colors hover:text-foreground data-[selected]:bg-background data-[selected]:text-foreground data-[selected]:shadow-sm'
    : '-mb-px h-10 cursor-pointer border-b-2 border-transparent px-3 text-muted-foreground outline-none transition-colors hover:text-foreground data-[selected]:border-primary data-[selected]:text-foreground'
)

function onChange(details: TabsValueChangeDetails) {
  if (!details.value) return
  fallback.value = details.value
  model.value = details.value
}
</script>

<template>
  <ArkTabs.Root
    :model-value="active"
    :default-value="props.defaultValue ?? props.items[0]?.value"
    @value-change="onChange"
    :class="cn('flex flex-col', props.class)"
  >
    <ArkTabs.List :class="cn(listClass, props.listClass)">
      <ArkTabs.Trigger
        v-for="item in props.items"
        :key="item.value"
        :value="item.value"
        :disabled="item.disabled"
        :class="
          cn(
            'flex items-center gap-2 text-sm font-medium whitespace-nowrap disabled:cursor-not-allowed disabled:opacity-50',
            props.fullWidth && 'flex-1 justify-center',
            triggerClass
          )
        "
      >
        <component :is="item.icon" v-if="item.icon" class="size-4 shrink-0" />
        {{ item.label }}
      </ArkTabs.Trigger>
    </ArkTabs.List>

    <ArkTabs.Content
      v-for="item in props.items"
      :key="item.value"
      :value="item.value"
      lazy-mount
      :class="cn('outline-none', props.contentClass)"
    >
      <slot :name="item.value" />
    </ArkTabs.Content>
  </ArkTabs.Root>
</template>
