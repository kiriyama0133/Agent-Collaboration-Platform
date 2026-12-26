<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Box, Copy, Minus, Square, X } from 'lucide-vue-next'
import type { DesktopWindowControls } from '@agent/platform'

/**
 * 统一顶部标题与扩展 Dock 栏：
 * - 桌面端无边框窗口承载拖拽与最小化/最大化/关闭按钮；
 * - Web 端退化为普通应用顶栏；
 * - 左、中、右三块插槽均开启 no-drag，供宿主挂载微应用面包屑、搜索框与快捷动作。
 */
const props = withDefaults(
  defineProps<{ controls?: DesktopWindowControls; title?: string; icon?: string }>(),
  {
    title: 'Agent Workspace',
  }
)

const maximized = ref(false)
const iconFailed = ref(false)
let unsubscribe: (() => void) | undefined

onMounted(async () => {
  if (!props.controls) return
  maximized.value = (await props.controls.getState()).maximized
  unsubscribe = props.controls.onStateChange((state) => {
    maximized.value = state.maximized
  })
})

onBeforeUnmount(() => unsubscribe?.())

const isMac = computed(() => props.controls?.platform === 'darwin')
const dragStyle = computed(() => (props.controls ? { WebkitAppRegion: 'drag' } : undefined))
const noDragStyle = computed(() => (props.controls ? { WebkitAppRegion: 'no-drag' } : undefined))

function toggleMaximize() {
  props.controls?.toggleMaximize()
}
</script>

<template>
  <header
    class="grid h-10 shrink-0 grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)] items-center gap-3 border-b border-border bg-card select-none"
    :style="dragStyle"
  >
    <!-- 左区：macOS 红绿灯占位 + 品牌标识 + top-left Dock（如工作目录面包屑） -->
    <div class="flex min-w-0 items-center gap-2 pl-3">
      <div v-if="isMac" class="w-[70px] shrink-0" />

      <div class="flex shrink-0 items-center gap-2">
        <img
          v-if="props.icon && !iconFailed"
          :src="props.icon"
          :alt="props.title"
          class="size-4.5 shrink-0 object-contain"
          @error="iconFailed = true"
        />
        <Box v-else class="size-4 shrink-0 text-primary" />
        <span class="hidden truncate text-[13px] font-semibold tracking-tight text-foreground sm:inline">
          {{ props.title }}
        </span>
      </div>

      <div
        v-if="$slots.left"
        class="flex min-w-0 items-center gap-1.5 overflow-hidden"
        :style="noDragStyle"
      >
        <slot name="left" />
      </div>
    </div>

    <!-- 中区：top-center Dock（如文件快速搜索框） -->
    <div class="flex items-center justify-center px-1" :style="noDragStyle">
      <slot name="center" />
    </div>

    <!-- 右区：top-right Dock（快捷新建动作）+ 桌面窗口控制按钮 -->
    <div class="flex h-full min-w-0 items-center justify-end">
      <div
        v-if="$slots.right"
        class="flex min-w-0 items-center gap-1.5 overflow-hidden px-2.5"
        :style="noDragStyle"
      >
        <slot name="right" />
      </div>

      <template v-if="props.controls && !isMac">
        <span v-if="$slots.right" class="h-4 w-px shrink-0 bg-border/80" />
        <div class="flex h-full shrink-0 items-stretch" :style="noDragStyle">
          <button
            type="button"
            class="flex w-10 cursor-pointer items-center justify-center text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
            aria-label="最小化"
            @click="props.controls.minimize()"
          >
            <Minus class="size-3.5" />
          </button>

          <button
            type="button"
            class="flex w-10 cursor-pointer items-center justify-center text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
            :aria-label="maximized ? '还原' : '最大化'"
            @click="toggleMaximize"
          >
            <Copy v-if="maximized" class="size-3" />
            <Square v-else class="size-3" />
          </button>

          <button
            type="button"
            class="flex w-10 cursor-pointer items-center justify-center text-muted-foreground transition-colors hover:bg-destructive hover:text-destructive-foreground"
            aria-label="关闭"
            @click="props.controls.close()"
          >
            <X class="size-3.5" />
          </button>
        </div>
      </template>
    </div>
  </header>
</template>
