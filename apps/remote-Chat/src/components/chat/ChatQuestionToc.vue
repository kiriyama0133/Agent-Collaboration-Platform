<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ArkToc } from '@agent/design-system'
import { ListTree } from 'lucide-vue-next'
import type { ChatMessage } from '../../stores/chatStore'

const MAX_TOC_QUESTIONS = 10

interface QuestionTocEntry {
  value: string
  title: string
  depth: number
  messageIndex: number
  orderNumber: number
}

const props = defineProps<{
  messages: readonly ChatMessage[]
  activeMessageId?: string | null
}>()

const emit = defineEmits<{
  jump: [messageIndex: number, messageId: string]
}>()

const allUserQuestions = computed<QuestionTocEntry[]>(() => {
  const result: QuestionTocEntry[] = []
  let seq = 0
  props.messages.forEach((msg, index) => {
    if (msg.role !== 'user') return
    seq += 1
    const raw = (msg.content || '').replace(/\s+/g, ' ').trim()
    const title = raw.length > 0 ? raw : `[图片附件]`
    result.push({
      value: msg.id,
      title,
      depth: 1,
      messageIndex: index,
      orderNumber: seq,
    })
  })
  return result
})

/** 滑动窗口：仅保留最近 10 个用户提问 */
const windowedQuestions = computed(() => allUserQuestions.value.slice(-MAX_TOC_QUESTIONS))

const selectedId = ref<string | null>(null)

watch(
  () => props.activeMessageId,
  (id) => {
    if (id) selectedId.value = id
  }
)

watch(
  () => windowedQuestions.value[windowedQuestions.value.length - 1]?.value,
  (lastId) => {
    if (!selectedId.value || !windowedQuestions.value.some((q) => q.value === selectedId.value)) {
      selectedId.value = lastId ?? null
    }
  },
  { immediate: true }
)

const activeIds = computed<string[]>(() => (selectedId.value ? [selectedId.value] : []))

function handleSelect(entry: QuestionTocEntry) {
  selectedId.value = entry.value
  emit('jump', entry.messageIndex, entry.value)
}
</script>

<template>
  <aside
    v-if="windowedQuestions.length > 0"
    class="hidden w-52 shrink-0 flex-col border-l border-border/70 bg-card/40 lg:flex"
  >
    <ArkToc.Root
      :items="windowedQuestions"
      :active-ids="activeIds"
      class="flex min-h-0 flex-1 flex-col overflow-hidden px-3 py-3"
    >
      <ArkToc.Nav class="flex min-h-0 flex-1 flex-col gap-2">
        <div class="flex items-center justify-between gap-1.5 px-1">
          <ArkToc.Title class="inline-flex items-center gap-1.5 text-[11px] font-semibold tracking-wide text-muted-foreground">
            <ListTree class="size-3.5 shrink-0 text-primary" />
            <span>提问目录</span>
          </ArkToc.Title>
          <span class="font-mono text-[10px] tabular-nums text-muted-foreground/75">
            {{ windowedQuestions.length }}/{{ MAX_TOC_QUESTIONS }}
          </span>
        </div>

        <ArkToc.List class="relative flex min-h-0 flex-1 flex-col gap-0.5 overflow-y-auto border-l border-border/70 pl-2">
          <ArkToc.Indicator class="pointer-events-none absolute -left-px w-0.5 rounded-full bg-primary transition-all duration-150" />
          <ArkToc.Item
            v-for="item in windowedQuestions"
            :key="item.value"
            :item="item"
            class="min-w-0"
          >
            <ArkToc.Link
              :item="item"
              :title="item.title"
              class="flex w-full cursor-pointer items-start gap-1.5 rounded-md px-2 py-1.5 text-left text-[11.5px] leading-snug text-muted-foreground transition-colors hover:bg-accent/60 hover:text-foreground data-[current]:bg-primary/10 data-[current]:font-medium data-[current]:text-primary"
              @click.prevent="handleSelect(item)"
            >
              <span class="mt-px shrink-0 font-mono text-[10px] opacity-60">
                {{ String(item.orderNumber).padStart(2, '0') }}
              </span>
              <span class="line-clamp-2 min-w-0 flex-1 break-words">{{ item.title }}</span>
            </ArkToc.Link>
          </ArkToc.Item>
        </ArkToc.List>
      </ArkToc.Nav>
    </ArkToc.Root>
  </aside>
</template>
