<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import type { OpenFile } from '../composables/useAgentWorkspace'
import EditorTab from './EditorTab.vue'

const props = defineProps<{ tabs: OpenFile[]; activePath?: string }>()
const emit = defineEmits<{ select: [path: string]; close: [path: string]; pin: [path: string] }>()

const pinned = computed(() => props.tabs.filter((tab) => tab.pinned))
const loose = computed(() => props.tabs.filter((tab) => !tab.pinned))

const strip = ref<HTMLElement>()

/** 标签条没有滚动条（会把 36px 的条压扁），竖向滚轮接管横向滚动 */
function onWheel(event: WheelEvent) {
  const box = strip.value
  if (!box || box.scrollWidth <= box.clientWidth) return

  box.scrollLeft += event.deltaY
  event.preventDefault()
}

/**
 * 切到被滚出视野的标签就把它拉回来。手算 scrollLeft 而不用 scrollIntoView：
 * 后者会连带滚动外层容器，整个编辑区会跟着跳一下。
 */
watch(
  () => props.activePath,
  async () => {
    await nextTick()

    const box = strip.value
    const tab = box?.querySelector<HTMLElement>('[data-active="true"]')
    if (!box || !tab) return

    const left = tab.offsetLeft
    const right = left + tab.offsetWidth
    if (left < box.scrollLeft) box.scrollLeft = left
    else if (right > box.scrollLeft + box.clientWidth) box.scrollLeft = right - box.clientWidth
  }
)
</script>

<template>
  <div class="flex min-w-0 flex-1 items-stretch">
    <!-- 固定组放在滚动区之外：再往右滚也还在最左边 -->
    <div v-if="pinned.length" class="flex shrink-0 items-stretch border-e border-border/60">
      <EditorTab
        v-for="tab in pinned"
        :key="tab.path"
        :tab="tab"
        :active="tab.path === activePath"
        @select="emit('select', tab.path)"
        @close="emit('close', tab.path)"
        @pin="emit('pin', tab.path)"
      />
    </div>

    <div
      ref="strip"
      class="tabs-strip relative flex min-w-0 flex-1 items-stretch overflow-x-auto"
      @wheel="onWheel"
    >
      <EditorTab
        v-for="tab in loose"
        :key="tab.path"
        :tab="tab"
        :active="tab.path === activePath"
        @select="emit('select', tab.path)"
        @close="emit('close', tab.path)"
        @pin="emit('pin', tab.path)"
      />
    </div>
  </div>
</template>

<style scoped>
/* 全局滚动条占 10px 布局高度，在 36px 的标签条里会把标签压到 26px */
.tabs-strip {
  scrollbar-width: none;
}

.tabs-strip::-webkit-scrollbar {
  display: none;
}
</style>
