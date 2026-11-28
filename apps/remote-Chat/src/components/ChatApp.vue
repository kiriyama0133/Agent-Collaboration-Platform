<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import MarkdownRender from 'markstream-vue'
import 'markstream-vue/index.css'
import { Button, Toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { LoaderCircle, MessageSquare, Send } from 'lucide-vue-next'
import { globalStore } from 'host_app/globalStore'
import { useChatSession } from '../composables/useChatSession'
import { useConversationSync } from '../composables/useConversationSync'

const { t } = useI18n()
const { messages, inputPrompt, isSending, activeConversation, sendMessage } = useChatSession()

useConversationSync()

const isDark = computed(() => globalStore.theme === 'dark')
const scrollContainer = ref<HTMLElement | null>(null)
// 用户往上翻看历史时不抢滚动位置
const stickToBottom = ref(true)

function onScroll() {
  const element = scrollContainer.value
  if (!element) return
  stickToBottom.value = element.scrollHeight - element.scrollTop - element.clientHeight < 80
}

function statusText(status: 'pending' | 'streaming' | 'done') {
  return status === 'pending' ? t('chat.thinking') : t('chat.streaming')
}

// 只依赖「长度」：流式追加时能触发，且不必 deep watch 整棵消息树
watch(
  () => messages.map((message) => `${message.status}:${message.content.length}`).join(','),
  async () => {
    if (!stickToBottom.value) return
    await nextTick()
    const element = scrollContainer.value
    element?.scrollTo({ top: element.scrollHeight })
  }
)
</script>

<template>
  <div class="flex h-full w-full flex-col bg-background text-foreground">
    <div class="flex h-12 shrink-0 items-center border-b border-border px-4">
      <h2 class="truncate text-sm font-semibold">
        {{ activeConversation?.title || t('chat.newConversation') }}
      </h2>
    </div>

    <div ref="scrollContainer" class="flex-1 overflow-y-auto px-4 py-6" @scroll.passive="onScroll">
      <div
        v-if="messages.length === 0"
        class="flex h-full flex-col items-center justify-center gap-2 text-muted-foreground"
      >
        <MessageSquare class="size-8 opacity-40" />
        <p class="text-sm">{{ t('chat.emptyHint') }}</p>
      </div>

      <div v-else class="mx-auto flex max-w-3xl flex-col gap-6">
        <template v-for="message in messages" :key="message.id">
          <!-- 用户消息只做纯文本气泡，不参与 Markdown 流式渲染 -->
          <div v-if="message.role === 'user'" class="flex justify-end">
            <div
              class="max-w-[80%] whitespace-pre-wrap rounded-2xl bg-primary px-4 py-2.5 text-sm leading-relaxed text-primary-foreground"
            >
              {{ message.content }}
            </div>
          </div>

          <div v-else class="min-w-0 text-sm leading-relaxed">
            <div
              v-if="message.status !== 'done'"
              class="mb-2 flex items-center gap-2 text-xs text-muted-foreground"
            >
              <LoaderCircle v-if="message.status === 'pending'" class="size-3.5 animate-spin" />
              <span v-else class="relative flex size-1.5">
                <span class="absolute inline-flex size-full animate-ping rounded-full bg-primary/60" />
                <span class="relative inline-flex size-1.5 rounded-full bg-primary" />
              </span>
              {{ statusText(message.status) }}
            </div>

            <MarkdownRender
              v-if="message.content"
              mode="chat"
              :content="message.content"
              :final="message.status === 'done'"
              :is-dark="isDark"
              :typewriter="message.status === 'streaming'"
              smooth-streaming="auto"
              :max-live-nodes="0"
              :batch-rendering="true"
              :render-batch-size="16"
              :render-batch-delay="8"
              :render-batch-budget-ms="4"
              :fade="false"
            />
          </div>
        </template>
      </div>
    </div>

    <form class="shrink-0 border-t border-border p-3" @submit.prevent="sendMessage">
      <div class="mx-auto flex max-w-3xl items-end gap-2">
        <textarea
          v-model="inputPrompt"
          rows="1"
          :placeholder="t('chat.inputPlaceholder')"
          class="max-h-40 min-h-10 flex-1 resize-none rounded-xl border border-input bg-background px-3 py-2.5 text-sm outline-none focus:ring-2 focus:ring-ring"
          @keydown.enter.exact.prevent="sendMessage"
        />
        <Button type="submit" size="icon" :disabled="isSending || !inputPrompt.trim()">
          <Send class="size-4" />
        </Button>
      </div>
    </form>

    <Toaster />
  </div>
</template>
