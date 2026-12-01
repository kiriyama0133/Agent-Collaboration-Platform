<script setup lang="ts">
import { computed, type HTMLAttributes } from 'vue'
import {
  SplitterPanel as ArkSplitterPanel,
  SplitterResizeTrigger as ArkSplitterResizeTrigger,
  SplitterRoot as ArkSplitterRoot,
  type SplitterResizeDetails,
  type SplitterResizeEndDetails,
} from '@ark-ui/vue/splitter'
import { cn } from '../../../lib/utils'
import type { SplitterOrientation, SplitterPanel } from './types'

interface Props {
  /** 必须用常量数组：zag 内部会 normalize 它，每次渲染新建对象会让尺寸重置 */
  panels: SplitterPanel[]
  /** 受控尺寸（百分比数组），配合 @update:size 使用 */
  size?: number[]
  /** 非受控初始尺寸（百分比数组） */
  defaultSize?: number[]
  orientation?: SplitterOrientation
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), { orientation: 'horizontal' })

const emit = defineEmits<{
  'update:size': [size: number[]]
  resizeEnd: [size: number[]]
}>()

/** 两个都传会让 zag 拿 size 当受控值，未受控时只传 defaultSize */
const sizeProps = computed(() => (props.size ? { size: props.size } : { defaultSize: props.defaultSize }))

/**
 * 视觉上是一条 1px 发丝线，热区靠 ::before 向两侧各撑 4px。
 * 拖动状态由 zag 写在 data-dragging 上，不自己维护布尔值。
 */
const triggerClass = cn(
  'relative shrink-0 bg-border transition-colors hover:bg-ring/40 data-[dragging]:bg-ring focus-visible:outline-none',
  'data-[orientation=horizontal]:w-px data-[orientation=horizontal]:cursor-col-resize',
  'data-[orientation=vertical]:h-px data-[orientation=vertical]:cursor-row-resize',
  "before:absolute before:content-['']",
  'data-[orientation=horizontal]:before:inset-y-0 data-[orientation=horizontal]:before:-inset-x-1',
  'data-[orientation=vertical]:before:inset-x-0 data-[orientation=vertical]:before:-inset-y-1'
)

/** 拖动过程中就要回吐尺寸，否则受控模式下面板会卡住不动 */
function onResize(details: SplitterResizeDetails) {
  if (props.size) emit('update:size', details.size)
}

function onResizeEnd(details: SplitterResizeEndDetails) {
  emit('resizeEnd', details.size)
}
</script>

<template>
  <div :class="cn('flex min-h-0 min-w-0 flex-1', props.class)">
    <ArkSplitterRoot
      :panels="props.panels"
      :orientation="props.orientation"
      v-bind="sizeProps"
      @resize="onResize"
      @resize-end="onResizeEnd"
    >
      <template v-for="(panel, index) in props.panels" :key="panel.id">
        <ArkSplitterPanel :id="panel.id" class="flex min-h-0 min-w-0 flex-col overflow-hidden">
          <slot :name="panel.id" />
        </ArkSplitterPanel>
        <ArkSplitterResizeTrigger
          v-if="index < props.panels.length - 1"
          :id="`${panel.id}:${props.panels[index + 1]?.id}`"
          :class="triggerClass"
        />
      </template>
    </ArkSplitterRoot>
  </div>
</template>
