<script setup lang="ts">
import { ref, shallowRef, watch, type Component } from 'vue'
import { Skeleton } from '@agent/design-system'

/** 骨架屏最短展示时长，避免远端模块命中缓存时一闪而过 */
const MIN_PLACEHOLDER_MS = 200

const props = defineProps<{
  loader?: () => Promise<{ default: Component }>
}>()

const component = shallowRef<Component | null>(null)
const isPlaceholder = ref(false)
let requestId = 0

watch(
  () => props.loader,
  async (loader) => {
    const id = ++requestId
    component.value = null
    isPlaceholder.value = Boolean(loader)
    if (!loader) return

    const startedAt = performance.now()
    try {
      const module = await loader()
      const remaining = MIN_PLACEHOLDER_MS - (performance.now() - startedAt)
      if (remaining > 0) await new Promise((resolve) => setTimeout(resolve, remaining))
      if (id === requestId) component.value = module.default
    } catch (error) {
      console.error('[remote] sidebar load failed', error)
    } finally {
      if (id === requestId) isPlaceholder.value = false
    }
  },
  { immediate: true }
)
</script>

<template>
  <div class="h-full">
    <div v-if="isPlaceholder" class="space-y-1.5 px-1">
      <Skeleton
        v-for="row in 6"
        :key="row"
        class="h-8"
        :class="row % 3 === 0 ? 'w-2/3' : 'w-full'"
      />
    </div>
    <component :is="component" v-else-if="component" class="h-full" />
  </div>
</template>
