<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'

const emit = defineEmits<{ measure: [height: number] }>()

const root = ref<HTMLElement | null>(null)
let observer: ResizeObserver | undefined

onMounted(() => {
  const node = root.value
  if (!node) return
  observer = new ResizeObserver(() => emit('measure', node.offsetHeight))
  observer.observe(node)
})

onBeforeUnmount(() => observer?.disconnect())
</script>

<template>
  <!-- flow-root 建 BFC：子元素的外边距不会被折叠到测量容器外面，量到的高度才是真实的 -->
  <div ref="root" class="[display:flow-root]">
    <slot />
  </div>
</template>
