<script setup lang="ts">
import { computed, defineAsyncComponent, ref } from 'vue'
import { useI18n } from '@agent/locales'
import { Brain, ChevronDown, LoaderCircle, Wrench, X } from 'lucide-vue-next'
import { countLineChanges } from '../diff-view/diff-stat'
import type { AgentStep } from './types'

// 高亮语法表接近一百 KB，只有真出现文件变更才值得付这笔钱
const DiffView = defineAsyncComponent(() =>
  import('../diff-view').then((module) => module.DiffView)
)

const props = defineProps<{ step: AgentStep; theme?: 'light' | 'dark' }>()

const { t } = useI18n()

const PREVIEW_CHAR_LIMIT = 480

const expanded = ref(false)
const argsExpanded = ref(false)
const resultExpanded = ref(false)
// 默认折叠重型语法高亮 DiffView（头部仍直接展示文件名与 +added/-removed 统计），避免多文件修改轮次同时挂载十几个高亮表格导致内存暴涨与拖拽卡顿
const diffOpen = ref(false)

const title = computed(() =>
  props.step.kind === 'tool' ? (props.step.toolName ?? t('chat.trace.tool')) : t('chat.trace.thought')
)

const duration = computed(() => {
  if (props.step.durationMs === undefined) return ''
  return props.step.durationMs < 1000 ? `${props.step.durationMs}ms` : `${(props.step.durationMs / 1000).toFixed(1)}s`
})

const change = computed(() => props.step.change)
const fileName = computed(() => change.value?.path.slice(change.value.path.lastIndexOf('/') + 1) ?? '')
const stat = computed(() => (change.value ? countLineChanges(change.value.before, change.value.after) : undefined))

const sanitizedArgs = computed<Record<string, unknown> | null>(() => {
  if (props.step.args == null || typeof props.step.args !== 'object') return null
  const args = props.step.args as Record<string, unknown>
  if (!change.value) return args

  // 写工具的参数里塞着整份文件内容，和下面的 diff 重复，删掉只看路径这类元信息
  const rest = { ...args }
  delete rest.content
  delete rest.old_string
  delete rest.new_string
  return Object.keys(rest).length > 0 ? rest : null
})

// 折叠态仅做紧凑 JSON 截断，点击展开时才格式化完整缩进文本，避免每步常驻大体积 pretty JSON 字符串
const compactArgsSample = computed(() => {
  if (!sanitizedArgs.value) return ''
  try {
    return JSON.stringify(sanitizedArgs.value)
  } catch {
    return ''
  }
})

const argsOverflow = computed(() => compactArgsSample.value.length > PREVIEW_CHAR_LIMIT)
const argsText = computed(() => {
  if (!sanitizedArgs.value) return ''
  if (argsExpanded.value || !argsOverflow.value) {
    try {
      return JSON.stringify(sanitizedArgs.value, null, 2)
    } catch {
      return compactArgsSample.value
    }
  }
  return `${compactArgsSample.value.slice(0, PREVIEW_CHAR_LIMIT)}…`
})

const resultOverflow = computed(() => (props.step.result?.length ?? 0) > PREVIEW_CHAR_LIMIT)
const resultText = computed(() => {
  const raw = props.step.result ?? ''
  return resultOverflow.value && !resultExpanded.value ? `${raw.slice(0, PREVIEW_CHAR_LIMIT)}…` : raw
})

// 推理文本可能很长，超过三行才折叠
const clippable = computed(
  () => props.step.content.length > 180 || props.step.content.split('\n').length > 3
)

const dotClass = computed(() => {
  if (props.step.status === 'failed') return 'border-destructive/40 bg-destructive/10 text-destructive'
  if (props.step.status === 'running') return 'border-primary/40 bg-primary/10 text-primary'
  return 'border-border bg-background text-muted-foreground'
})
</script>

<template>
  <!-- 竖线由伪元素画：从当前圆点连到下一个圆点，最后一项不画 -->
  <li
    class="relative pl-5 before:absolute before:left-[6.5px] before:top-4 before:-bottom-3 before:w-px before:bg-border last:before:hidden"
  >
    <span
      class="absolute left-0 top-0.5 flex size-3.5 items-center justify-center rounded-full border"
      :class="dotClass"
    >
      <LoaderCircle v-if="step.status === 'running'" class="size-2.5 animate-spin" />
      <X v-else-if="step.status === 'failed'" class="size-2.5" />
      <Wrench v-else-if="step.kind === 'tool'" class="size-2.5" />
      <Brain v-else class="size-2.5" />
    </span>

    <div class="flex items-baseline gap-2">
      <span class="truncate text-xs font-medium text-foreground">{{ title }}</span>
      <span v-if="duration" class="shrink-0 font-mono text-[10px] tabular-nums text-muted-foreground">
        {{ duration }}
      </span>
    </div>

    <p
      v-if="step.kind === 'thought' && step.content"
      class="mt-1 whitespace-pre-wrap text-[11px] leading-relaxed text-muted-foreground"
      :class="[clippable && !expanded ? 'line-clamp-3' : '', clippable ? 'cursor-pointer' : '']"
      @click="expanded = !expanded"
    >
      {{ step.content }}
    </p>

    <template v-if="argsText">
      <div class="mt-1 flex items-center justify-between gap-2 text-[10px] uppercase tracking-wide text-muted-foreground/70">
        <span>{{ t('chat.trace.args') }}</span>
        <button
          v-if="argsOverflow"
          type="button"
          class="cursor-pointer normal-case text-primary hover:underline"
          @click="argsExpanded = !argsExpanded"
        >
          {{ argsExpanded ? '收起' : `展开 (${compactArgsSample.length})` }}
        </button>
      </div>
      <pre
        class="mt-0.5 max-h-24 overflow-auto rounded-md bg-background/80 p-2 font-mono text-[11px] leading-relaxed text-foreground/80"
      >{{ argsText }}</pre>
    </template>

    <template v-if="change && stat">
      <button
        type="button"
        class="mt-1.5 flex w-full cursor-pointer items-center gap-2 rounded-md border border-border bg-background/80 px-2 py-1 text-left text-[11px] transition-colors hover:bg-muted/70"
        :aria-expanded="diffOpen"
        @click="diffOpen = !diffOpen"
      >
        <span class="min-w-0 flex-1 truncate font-mono text-foreground/80">{{ fileName }}</span>
        <span v-if="stat.added" class="shrink-0 font-mono tabular-nums text-emerald-600">+{{ stat.added }}</span>
        <span v-if="stat.removed" class="shrink-0 font-mono tabular-nums text-rose-600">−{{ stat.removed }}</span>
        <span v-if="!stat.added && !stat.removed" class="shrink-0 text-muted-foreground">
          {{ t('chat.trace.noChanges') }}
        </span>
        <ChevronDown
          class="size-3 shrink-0 text-muted-foreground transition-transform duration-200"
          :class="diffOpen ? 'rotate-180' : ''"
        />
      </button>

      <DiffView
        v-if="diffOpen"
        class="mt-1"
        :before="change.before"
        :after="change.after"
        :path="change.path"
        :theme="theme ?? 'light'"
        :max-height="240"
      />
    </template>

    <template v-if="step.images?.length">
      <div class="mt-1 text-[10px] uppercase tracking-wide text-muted-foreground/70">
        {{ t('chat.trace.image') }}
      </div>
      <!-- 截图是模型看到的东西，回看时也要能看见；懒加载+异步解码防止多步截图同时驻留未压缩位图 -->
      <img
        v-for="image in step.images"
        :key="image.name"
        :src="image.dataUrl"
        :alt="image.name"
        loading="lazy"
        decoding="async"
        class="mt-1 max-h-48 w-auto rounded-md border border-border"
        data-snapshot-ignore
      />
    </template>

    <template v-if="step.result">
      <div class="mt-1 flex items-center justify-between gap-2 text-[10px] uppercase tracking-wide text-muted-foreground/70">
        <span>{{ t('chat.trace.result') }}</span>
        <button
          v-if="resultOverflow"
          type="button"
          class="cursor-pointer normal-case text-primary hover:underline"
          @click="resultExpanded = !resultExpanded"
        >
          {{ resultExpanded ? '收起' : `展开 (${step.result.length})` }}
        </button>
      </div>
      <pre
        class="mt-0.5 max-h-24 overflow-auto rounded-md bg-background/80 p-2 font-mono text-[11px] leading-relaxed text-foreground/80"
      >{{ resultText }}</pre>
    </template>
  </li>
</template>
