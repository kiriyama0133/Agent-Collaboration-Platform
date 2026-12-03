<script setup lang="ts">
import { computed, type HTMLAttributes } from 'vue'
import { Drawer as ArkDrawer } from '@ark-ui/vue/drawer'
import { X } from 'lucide-vue-next'
import { cn } from '../../../lib/utils'
import type { DrawerSide, DrawerSize } from './types'

interface Props {
  title?: string
  description?: string
  side?: DrawerSide
  size?: DrawerSize
  /**
   * 模态会压住整个页面并抢焦点。看着日志还要接着操作时用默认的 false，
   * 需要"必须处理完才能走"时才开。
   */
  modal?: boolean
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  side: 'right',
  size: 'md',
  modal: false,
})

const open = defineModel<boolean>({ default: false })

const POSITIONER: Record<DrawerSide, string> = {
  right: 'fixed inset-0 z-50 flex justify-end',
  left: 'fixed inset-0 z-50 flex justify-start',
  bottom: 'fixed inset-0 z-50 flex items-end',
}

/** 侧边按宽度切、底部按高度切；宽度用固定像素，长命令行不会被挤成竖排 */
const PANEL: Record<DrawerSide, Record<DrawerSize, string>> = {
  right: { sm: 'w-80', md: 'w-[26rem]', lg: 'w-[34rem]', xl: 'w-[44rem]' },
  left: { sm: 'w-80', md: 'w-[26rem]', lg: 'w-[34rem]', xl: 'w-[44rem]' },
  bottom: { sm: 'h-[30vh]', md: 'h-[45vh]', lg: 'h-[62vh]', xl: 'h-[80vh]' },
}

const frame = computed(() => (props.side === 'bottom' ? 'w-full border-t' : 'h-full border-s'))

/** 非模态时定位层铺满全屏，必须让它透传点击，否则整页都点不动 */
const positionerClass = computed(() => cn(POSITIONER[props.side], !props.modal && 'pointer-events-none'))
const contentClass = computed(() => cn(PANEL[props.side][props.size], frame.value, !props.modal && 'pointer-events-auto'))
</script>

<template>
  <ArkDrawer.Root v-model:open="open" :modal="props.modal" :prevent-scroll="props.modal" unmount-on-exit>
    <ArkDrawer.Backdrop v-if="props.modal" class="fixed inset-0 z-40 bg-black/30" />

    <ArkDrawer.Positioner :class="positionerClass">
      <ArkDrawer.Content
        :class="
          cn(
            'flex flex-col border-border bg-background text-foreground shadow-2xl outline-none',
            contentClass,
            props.class
          )
        "
      >
        <header class="flex shrink-0 items-start gap-3 border-b border-border px-4 py-3">
          <div class="min-w-0 flex-1">
            <ArkDrawer.Title class="truncate text-sm font-medium text-foreground">
              <slot name="title">{{ props.title }}</slot>
            </ArkDrawer.Title>
            <ArkDrawer.Description v-if="props.description" class="mt-0.5 truncate text-xs text-muted-foreground">
              {{ props.description }}
            </ArkDrawer.Description>
          </div>

          <div class="flex shrink-0 items-center gap-1">
            <slot name="actions" />
            <ArkDrawer.CloseTrigger
              class="flex size-7 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
            >
              <X class="size-4" />
            </ArkDrawer.CloseTrigger>
          </div>
        </header>

        <div class="min-h-0 flex-1 overflow-auto">
          <slot />
        </div>

        <footer v-if="$slots.footer" class="shrink-0 border-t border-border px-4 py-2">
          <slot name="footer" />
        </footer>
      </ArkDrawer.Content>
    </ArkDrawer.Positioner>
  </ArkDrawer.Root>
</template>
