<script setup lang="ts">
import { computed } from 'vue'
import { Diff } from 'vue-diff-next'
import 'vue-diff-next/style.css'
import { diffLanguageOf } from './language'

const props = withDefaults(
  defineProps<{
    before?: string
    after?: string
    /** 只用来推语言高亮，不读文件 */
    path?: string
    mode?: 'split' | 'unified'
    theme?: 'light' | 'dark'
    maxHeight?: number
  }>(),
  { mode: 'unified', theme: 'light', maxHeight: 320 }
)

const totalLines = computed(() => (props.before ?? '').split('\n').length + (props.after ?? '').split('\n').length)

/**
 * 超过两百多行等于「整个文件重写」：不开虚拟滚动会一次性种几千个 DOM 节点把面板卡住，
 * 开着只是多一个固定高度的滚动区，没有代价。
 */
const virtualScroll = computed(() =>
  totalLines.value > 240 ? { height: props.maxHeight, lineMinHeight: 20, delay: 60 } : false
)
</script>

<template>
  <div class="diff-view overflow-hidden rounded-md border border-border" :style="{ '--diff-max-height': `${maxHeight}px` }">
    <Diff
      :mode="mode"
      :theme="theme"
      :language="diffLanguageOf(path)"
      :prev="before ?? ''"
      :current="after ?? ''"
      folding
      fold-marker="hunk"
      :virtual-scroll="virtualScroll"
      :wrap="false"
    />
  </div>
</template>

<style scoped>
.diff-view :deep(.vue-diff-wrapper) {
  --vue-diff-font-size: 12px;
  --vue-diff-line-height: 1.55;
  --vue-diff-gutter-width: 44px;
}

/* 小 diff 也不许把对话区撑成整屏；大 diff 的高度由 virtualScroll 自己管 */
.diff-view :deep(.vue-diff-viewer) {
  max-height: var(--diff-max-height);
}
</style>
