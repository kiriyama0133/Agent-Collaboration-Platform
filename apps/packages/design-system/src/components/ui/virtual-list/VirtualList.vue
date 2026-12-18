<script setup lang="ts" generic="T">
import {
  computed,
  nextTick,
  onBeforeUnmount,
  onMounted,
  ref,
  shallowRef,
  watch,
  type HTMLAttributes,
} from 'vue'
import { useEventListener, useVirtualList } from '@vueuse/core'
import { cn } from '../../../lib/utils'
import VirtualListItem from './VirtualListItem.vue'

interface Props {
  items: readonly T[]
  /** 稳定 key：测量缓存与 v-for 都靠它，重排后必须不变 */
  itemKey: (item: T, index: number) => string
  /** 未测量前的估算高度，偏差越大首屏滚动条越容易跳 */
  estimateSize?: number
  /** 视口上下各多渲染多少项 */
  overscan?: number
  /** 贴底跟随：内容变长自动滚到底部，用户上翻后停手，回到底部自动恢复 */
  followLatest?: boolean
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  estimateSize: 120,
  overscan: 5,
  followLatest: false,
})

defineSlots<{ default(scope: { item: T; index: number }): unknown }>()

/** key → 实测高度（shallowRef + 单帧批量合并更新，避免拖拽分栏或流式输出时同一帧内多次重算整表高度） */
const heights = shallowRef<Record<string, number>>({})
const pendingMeasures = new Map<string, number>()
let measureFrame = 0
const TELEMETRY_KEY = Symbol.for('@kiriyama-agent/webmcp-telemetry')

function heightAt(index: number): number {
  const item = props.items[index]
  if (item === undefined) return props.estimateSize
  return heights.value[props.itemKey(item, index)] ?? props.estimateSize
}

const { list, containerProps, wrapperProps, scrollTo } = useVirtualList(computed(() => props.items), {
  itemHeight: heightAt,
  overscan: props.overscan,
})

const following = ref(props.followLatest)
watch(
  () => props.followLatest,
  (value) => {
    following.value = value
  }
)

let frame = 0

/** rAF 合帧：流式期间每次测量都会调用，逐帧滚一条就够 */
function scrollToBottom(behavior: ScrollBehavior = 'auto') {
  cancelAnimationFrame(frame)
  frame = requestAnimationFrame(() => {
    const element = containerProps.ref.value
    if (!element) return
    following.value = true
    element.scrollTo({ top: element.scrollHeight, behavior })
  })
}

useEventListener(
  containerProps.ref,
  'scroll',
  () => {
    const element = containerProps.ref.value
    if (!element || !props.followLatest) return
    // 留 32px 容差：底部亚像素误差不该被判成「用户上翻了」
    following.value = element.scrollHeight - element.scrollTop - element.clientHeight < 32
  },
  { passive: true }
)

function flushPendingMeasures() {
  measureFrame = 0
  if (pendingMeasures.size === 0) return

  const current = heights.value
  let next: Record<string, number> | null = null
  for (const [key, height] of pendingMeasures) {
    if (current[key] !== height) {
      if (!next) next = { ...current }
      next[key] = height
    }
  }
  pendingMeasures.clear()
  if (!next) return

  const counters = (globalThis as Record<PropertyKey, unknown>)[TELEMETRY_KEY] as
    | { virtualListRafFlushes?: number }
    | undefined
  if (counters && typeof counters.virtualListRafFlushes === 'number') {
    counters.virtualListRafFlushes += 1
  }

  heights.value = next
  if (props.followLatest && following.value) scrollToBottom()
}

function onMeasure(key: string, height: number) {
  if (heights.value[key] === height && !pendingMeasures.has(key)) return
  pendingMeasures.set(key, height)
  if (!measureFrame) {
    measureFrame = requestAnimationFrame(flushPendingMeasures)
  }
}

watch(
  () => props.items,
  (items) => {
    pendingMeasures.clear()
    const live = new Set(items.map((item, index) => props.itemKey(item, index)))
    const kept: Record<string, number> = {}
    for (const [key, height] of Object.entries(heights.value)) {
      if (live.has(key)) kept[key] = height
    }
    heights.value = kept
    // 整体替换时总高度可能没变，vueuse 不会自己重算可见区间
    void nextTick(() => containerProps.onScroll())
    if (props.followLatest) scrollToBottom()
  }
)

watch(
  () => props.items.length,
  (next, previous) => {
    if (next > previous && props.followLatest && following.value) scrollToBottom()
  },
  { flush: 'post' }
)

onMounted(() => {
  if (props.followLatest) scrollToBottom()
})

onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  cancelAnimationFrame(measureFrame)
})

defineExpose({
  scrollToBottom,
  scrollToIndex: (index: number) => scrollTo(index, { block: 'start' }),
  following,
})
</script>

<template>
  <div
    v-bind="containerProps"
    data-virtual-list
    :class="cn('min-h-0 [overflow-anchor:none]', props.class)"
  >
    <div v-bind="wrapperProps">
      <VirtualListItem
        v-for="entry in list"
        :key="props.itemKey(entry.data, entry.index)"
        @measure="onMeasure(props.itemKey(entry.data, entry.index), $event)"
      >
        <slot :item="entry.data" :index="entry.index" />
      </VirtualListItem>
    </div>
  </div>
</template>
