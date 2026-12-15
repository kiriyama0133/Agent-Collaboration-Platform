<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from '@agent/locales'
import type { ChatUsage } from '@kiriyama-agent/remote-sdk'
import type { ChatContextSnapshot } from '../../stores/chatStore'

const props = defineProps<{
  usage?: ChatUsage
  context?: ChatContextSnapshot
}>()

const { t } = useI18n()

function format(value: number) {
  return value.toLocaleString()
}

// cached 是 input 的子集、reasoning 是 output 的子集，两两并列展示，不做相加
const usageText = computed(() => {
  const usage = props.usage
  if (!usage) return ''

  const parts = [
    t('chat.trace.usageInput', { value: format(usage.inputTokens) }),
    t('chat.trace.usageOutput', { value: format(usage.outputTokens) }),
  ]

  if (usage.cachedInputTokens > 0) {
    parts.push(t('chat.trace.usageCached', { value: format(usage.cachedInputTokens) }))
  }

  if (usage.reasoningTokens > 0) {
    parts.push(t('chat.trace.usageReasoning', { value: format(usage.reasoningTokens) }))
  }

  return parts.join(' · ')
})

const contextText = computed(() => {
  const context = props.context
  if (!context) return ''
  return t('chat.trace.contextUsage', {
    used: format(context.estimatedInputTokens),
    budget: format(context.budgetTokens),
  })
})

const trimmedText = computed(() => {
  const context = props.context
  if (!context || context.droppedMessages === 0) return ''
  return t('chat.trace.contextTrimmed', { count: context.droppedMessages })
})
</script>

<template>
  <div
    v-if="usageText || contextText"
    class="mt-2 flex flex-wrap items-center gap-x-2 gap-y-1 text-[11px] text-muted-foreground"
  >
    <span v-if="usageText" class="font-mono tabular-nums">{{ usageText }}</span>
    <span v-if="contextText" class="font-mono tabular-nums opacity-70">{{ contextText }}</span>
    <span
      v-if="trimmedText"
      class="rounded-full border border-amber-500/30 bg-amber-500/10 px-2 py-0.5 text-amber-700 dark:text-amber-400"
    >
      {{ trimmedText }}
    </span>
  </div>
</template>
