<script setup lang="ts">
import { computed, type HTMLAttributes } from 'vue'
import { Menu as ArkMenu } from '@ark-ui/vue/menu'
import { cn } from '../../../lib/utils'
import type { DropdownItem } from './types'

interface Props {
  items: DropdownItem[]
  /** 菜单相对触发器的水平对齐方式 */
  align?: 'start' | 'end'
  disabled?: boolean
  contentClass?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  align: 'end',
  disabled: false,
})

const emit = defineEmits<{ select: [value: string] }>()

const positioning = computed(() => ({
  placement: props.align === 'end' ? ('bottom-end' as const) : ('bottom-start' as const),
  gutter: 6,
}))

function itemClass(item: DropdownItem) {
  return cn(
    'flex cursor-pointer items-center gap-2.5 rounded-lg px-2.5 py-2 text-sm outline-none transition-colors',
    'data-[highlighted]:bg-accent data-[highlighted]:text-accent-foreground',
    'data-[disabled]:pointer-events-none data-[disabled]:opacity-50',
    item.danger && 'text-destructive data-[highlighted]:bg-destructive/10 data-[highlighted]:text-destructive'
  )
}
</script>

<template>
  <ArkMenu.Root
    :positioning="positioning"
    :disabled="props.disabled"
    @select="(details) => emit('select', details.value)"
  >
    <ArkMenu.Trigger as-child>
      <slot name="trigger" />
    </ArkMenu.Trigger>

    <ArkMenu.Positioner>
      <ArkMenu.Content
        :class="
          cn(
            'z-50 min-w-44 animate-dropdown-in rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg outline-none',
            props.contentClass
          )
        "
      >
        <template v-for="item in props.items" :key="item.value">
          <ArkMenu.Separator v-if="item.separatorBefore" class="my-1 h-px bg-border" />
          <ArkMenu.Item :value="item.value" :disabled="item.disabled" :class="itemClass(item)">
            <component :is="item.icon" v-if="item.icon" class="size-4 shrink-0" />
            <span class="truncate">{{ item.label }}</span>
          </ArkMenu.Item>
        </template>
      </ArkMenu.Content>
    </ArkMenu.Positioner>
  </ArkMenu.Root>
</template>
