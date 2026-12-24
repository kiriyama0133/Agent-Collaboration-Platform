<script setup lang="ts">
import { onErrorCaptured, ref } from 'vue'
import { Button } from '@agent/design-system'
import { useI18n } from '@agent/locales'

/**
 * 远端在渲染期抛错时，Vue 只会把那一棵子树置空，宿主毫无察觉——
 * 表现就是「主体一片白」而且点别的应用也不切换（上一次的 DOM 停在原地）。
 * 这里接住错误换成可见的失败面板，重试/切换都有出口。
 */
const emit = defineEmits<{ retry: [] }>()

const { t } = useI18n()
const failure = ref<{ message: string; origin?: string }>()

onErrorCaptured((error, _instance, info) => {
  // 控制台照常留一份，面板只放能定位的那一行
  console.error(`[remote] ${info}`, error)
  failure.value = {
    message: error instanceof Error ? error.message : String(error),
    origin: error instanceof Error ? error.stack?.split('\n')[1]?.trim() : undefined,
  }
  return false
})

function retry() {
  failure.value = undefined
  emit('retry')
}
</script>

<template>
  <div class="h-full min-h-0 w-full overflow-hidden">
    <div
      v-if="failure"
      class="flex h-full w-full flex-col items-center justify-center gap-3 rounded-xl border border-dashed border-destructive/40 bg-destructive/5 p-6 text-center"
    >
      <p class="text-sm font-medium text-foreground">{{ t('remote.crashTitle') }}</p>
      <p class="max-w-lg font-mono text-xs break-words text-destructive">{{ failure.message }}</p>
      <p v-if="failure.origin" class="max-w-lg truncate font-mono text-[11px] text-muted-foreground">
        {{ failure.origin }}
      </p>
      <p class="text-xs text-muted-foreground">{{ t('remote.crashHint') }}</p>
      <Button variant="default" size="sm" @click="retry">{{ t('remote.retry') }}</Button>
    </div>

    <slot v-else />
  </div>
</template>
