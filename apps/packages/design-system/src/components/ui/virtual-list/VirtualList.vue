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
import { ArrowDown } from 'lucide-vue-next'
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
  /** 是否在远离底部时显示右下角浮动「回到底部」按钮（默认跟随 followLatest） */
  showScrollToBottom?: boolean
  class?: HTMLAttributes['class']
}

const props = withDefaults(defineProps<Props>(), {
  estimateSize: 120,
  overscan: 5,
  followLatest: false,
  showScrollToBottom: undefined,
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
const isOverflowing = ref(false)
/** 切换会话/首次挂载后的贴底稳定窗口：防止异步高度测量被误判为用户上翻 */
let pinToBottomUntil = 0

watch(
  () => props.followLatest,
  (value) => {
    following.value = value
  }
)

let frame = 0
let overflowFrame = 0
let scrollCheckFrame = 0

function armInitialPin(durationMs = 450) {
  if (!props.followLatest) return
  following.value = true
  pinToBottomUntil = performance.now() + durationMs
}

function updateOverflowState() {
  const element = containerProps.ref.value
  if (!element) {
    isOverflowing.value = false
    return
  }
  isOverflowing.value = element.scrollHeight - element.clientHeight > 64
}

/** 延迟到下一帧读阶段检查溢出，避免在 DOM 写入后同步读 scrollHeight 触发强制样式重算 */
function scheduleOverflowCheck() {
  if (overflowFrame) return
  overflowFrame = requestAnimationFrame(() => {
    overflowFrame = 0
    updateOverflowState()
  })
}

/** rAF 合帧：先读 scrollHeight/clientHeight 再写 scrollTop（Read-then-Write），零强制回流 */
function scrollToBottom(behavior: ScrollBehavior = 'auto') {
  cancelAnimationFrame(frame)
  frame = requestAnimationFrame(() => {
    frame = 0
    const element = containerProps.ref.value
    if (!element) return
    const scrollHeight = element.scrollHeight
    const clientHeight = element.clientHeight
    following.value = true
    isOverflowing.value = scrollHeight - clientHeight > 64
    element.scrollTo({ top: scrollHeight, behavior })
  })
}

// 用户主动向上滚轮或触摸拖动时，立即解除贴底保护窗口
useEventListener(
  containerProps.ref,
  'wheel',
  (event: WheelEvent) => {
    if (event.deltaY < 0) pinToBottomUntil = 0
  },
  { passive: true }
)

useEventListener(
  containerProps.ref,
  'touchstart',
  () => {
    pinToBottomUntil = 0
  },
  { passive: true }
)

useEventListener(
  containerProps.ref,
  'scroll',
  () => {
    if (scrollCheckFrame) return
    scrollCheckFrame = requestAnimationFrame(() => {
      scrollCheckFrame = 0
      const element = containerProps.ref.value
      if (!element) return
      const scrollHeight = element.scrollHeight
      const clientHeight = element.clientHeight
      isOverflowing.value = scrollHeight - clientHeight > 64
      if (!props.followLatest) return
      if (performance.now() < pinToBottomUntil) {
        return
      }
      // 留 48px 容差：底部亚像素误差不该被判成「用户上翻了」
      following.value = scrollHeight - element.scrollTop - clientHeight < 48
    })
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
  if (props.followLatest && following.value) {
    scrollToBottom()
  } else {
    scheduleOverflowCheck()
  }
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
    if (props.followLatest) armInitialPin(450)
    // 整体替换时总高度可能没变，vueuse 不会自己重算可见区间
    void nextTick(() => {
      containerProps.onScroll()
      if (props.followLatest) scrollToBottom()
      else scheduleOverflowCheck()
    })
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
  if (props.followLatest) {
    armInitialPin(450)
    scrollToBottom()
  }
})

onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  cancelAnimationFrame(measureFrame)
  cancelAnimationFrame(overflowFrame)
  cancelAnimationFrame(scrollCheckFrame)
})

function scrollToIndex(index: number) {
  pinToBottomUntil = 0
  following.value = false
  scrollTo(index, { block: 'start' })
}

const showFloatingButton = computed(() => {
  const enabled = props.showScrollToBottom ?? props.followLatest
  return enabled && !following.value && isOverflowing.value && props.items.length > 0
})

defineExpose({
  scrollToBottom,
  scrollToIndex,
  following,
  containerRef: containerProps.ref,
})
</script>

<template>
  <div :class="cn('relative flex min-h-0 flex-col overflow-hidden', props.class)">
    <div
      v-bind="containerProps"
      data-virtual-list
      class="min-h-0 flex-1 overflow-y-auto [contain:layout_style_paint] [overflow-anchor:none]"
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

    <Transition
      enter-active-class="transition duration-150 ease-out"
      enter-from-class="translate-y-2 opacity-0 scale-95"
      enter-to-class="translate-y-0 opacity-100 scale-100"
      leave-active-class="transition duration-100 ease-in"
      leave-from-class="translate-y-0 opacity-100 scale-100"
      leave-to-class="translate-y-2 opacity-0 scale-95"
    >
      <button
        v-if="showFloatingButton"
        type="button"
        aria-label="Scroll to bottom"
        class="absolute right-4 bottom-4 z-20 flex size-8 cursor-pointer items-center justify-center rounded-full border border-border bg-card/95 text-foreground shadow-md backdrop-blur-xs transition-colors hover:border-primary/40 hover:bg-accent hover:text-primary"
        @click="scrollToBottom('smooth')"
      >
        <ArrowDown class="size-4" />
      </button>
    </Transition>
  </div>
</template>
