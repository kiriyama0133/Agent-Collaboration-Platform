<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'

const emit = defineEmits<{ measure: [height: number] }>()

const root = ref<HTMLElement | null>(null)
let observer: ResizeObserver | undefined
let lastHeight = -1

const TELEMETRY_KEY = Symbol.for('@kiriyama-agent/webmcp-telemetry')

onMounted(() => {
  const node = root.value
  if (!node) return
  observer = new ResizeObserver((entries) => {
    const counters = (globalThis as Record<PropertyKey, unknown>)[TELEMETRY_KEY] as
      | { virtualListResizeCallbacks?: number }
      | undefined
    if (counters && typeof counters.virtualListResizeCallbacks === 'number') {
      counters.virtualListResizeCallbacks += 1
    }

    // 优先直接读取浏览器布局管线已算好的 borderBoxSize，避免 node.offsetHeight 触发强制同步重排（Reflow）
    const entry = entries[0]
    const rawHeight = entry?.borderBoxSize?.[0]?.blockSize ?? node.getBoundingClientRect().height
    const rounded = Math.round(rawHeight)
    if (rounded > 0 && rounded !== lastHeight) {
      lastHeight = rounded
      emit('measure', rounded)
    }
  })
  observer.observe(node)
})

onBeforeUnmount(() => observer?.disconnect())
</script>

<template>
  <!-- flow-root 建 BFC 避免外边距折叠；contain: layout style 隔离单条气泡内部 DOM 变动对兄弟节点重排的影响 -->
  <div ref="root" class="[display:flow-root] [contain:layout_style]">
    <slot />
  </div>
</template>
