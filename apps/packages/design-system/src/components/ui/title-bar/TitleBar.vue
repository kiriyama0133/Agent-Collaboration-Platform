<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { Copy, Minus, Square, X } from 'lucide-vue-next'
import type { DesktopWindowControls } from '@agent/platform'

/**
 * 无边框窗口的自绘标题栏。只负责"拖"和三个窗口动作，
 * 是否最大化由主进程推送——渲染进程自己记的状态会和真实窗口不同步。
 */
const props = withDefaults(
  defineProps<{ controls: DesktopWindowControls; title?: string; icon?: string }>(),
  {
    title: 'Agent',
  }
)

const maximized = ref(false)
let unsubscribe: (() => void) | undefined

onMounted(async () => {
  maximized.value = (await props.controls.getState()).maximized
  unsubscribe = props.controls.onStateChange((state) => {
    maximized.value = state.maximized
  })
})

onBeforeUnmount(() => unsubscribe?.())

const isMac = props.controls.platform === 'darwin'

function toggleMaximize() {
  props.controls.toggleMaximize()
}
</script>

<template>
  <header
    class="flex h-9 shrink-0 items-center border-b border-border bg-card select-none"
    style="-webkit-app-region: drag"
  >
    <!-- macOS 的 traffic lights 由系统绘制在左上角，留出位置避免压住 -->
    <div v-if="isMac" class="w-[78px] shrink-0" />

    <div class="flex min-w-0 flex-1 items-center gap-2 px-3">
      <img
        v-if="props.icon"
        :src="props.icon"
        :alt="props.title"
        class="size-4 shrink-0 object-contain"
      />
      <span v-else class="size-2 shrink-0 rounded-full bg-primary" />
      <span class="truncate text-xs font-medium text-muted-foreground">{{ props.title }}</span>
    </div>

    <div v-if="!isMac" class="flex h-full shrink-0 items-stretch" style="-webkit-app-region: no-drag">
      <button
        type="button"
        class="flex w-11 items-center justify-center text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
        aria-label="最小化"
        @click="props.controls.minimize()"
      >
        <Minus class="size-3.5" />
      </button>

      <button
        type="button"
        class="flex w-11 items-center justify-center text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
        :aria-label="maximized ? '还原' : '最大化'"
        @click="toggleMaximize"
      >
        <Copy v-if="maximized" class="size-3" />
        <Square v-else class="size-3" />
      </button>

      <button
        type="button"
        class="flex w-11 items-center justify-center text-muted-foreground transition-colors hover:bg-destructive hover:text-destructive-foreground"
        aria-label="关闭"
        @click="props.controls.close()"
      >
        <X class="size-3.5" />
      </button>
    </div>
  </header>
</template>
