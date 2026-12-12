<script setup lang="ts">
import { computed } from 'vue'
import { AgentTrace, Button, Skeleton, VirtualList } from '@agent/design-system'
import { MarkdownRender } from '@agent/design-system/markdown'
import { useI18n } from '@agent/locales'
import { AlertCircle, MessageSquare, Send, Square } from 'lucide-vue-next'
import { globalStore } from '@agent/app-state'
import type { ChatMessage } from '../stores/chatStore'
import { useChatSession } from '../composables/useChatSession'
import { useConversationSync } from '../composables/useConversationSync'
import { useDraftPersistence } from '../composables/useDraftPersistence'
import UsageBar from './trace/UsageBar.vue'

const { t } = useI18n()
const { messages, inputPrompt, isSending, isLoadingMessages, activeConversation, sendMessage, stopStreaming } =
  useChatSession()

useConversationSync()
useDraftPersistence(inputPrompt)

const isDark = computed(() => globalStore.theme === 'dark')

// 提到 setup 里做成稳定引用：模板内联对象会在每个 delta 上重建，白白重配一次代码块主题
const codeBlockProps = { theme: { light: 'vitesse-light', dark: 'vitesse-dark' } }

const keyOfMessage = (message: ChatMessage) => message.id
</script>

<template>
  <div class="flex h-full w-full flex-col bg-background text-foreground">
    <div class="flex h-12 shrink-0 items-center border-b border-border px-4">
      <h2 class="truncate text-sm font-semibold">
        {{ activeConversation?.title || t('chat.newConversation') }}
      </h2>
    </div>

    <!-- 切换会话时先上骨架屏：旧内容不能残留在新会话标题下 -->
    <div
      v-if="isLoadingMessages"
      class="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-6 overflow-y-auto px-4 py-6"
      aria-busy="true"
    >
      <div class="flex justify-end">
        <Skeleton class="h-9 w-40 rounded-2xl" />
      </div>
      <div class="space-y-2.5">
        <Skeleton class="h-3.5 w-11/12" />
        <Skeleton class="h-3.5 w-4/5" />
        <Skeleton class="h-3.5 w-2/3" />
      </div>
      <div class="flex justify-end">
        <Skeleton class="h-9 w-28 rounded-2xl" />
      </div>
      <div class="space-y-2.5">
        <Skeleton class="h-3.5 w-full" />
        <Skeleton class="h-3.5 w-3/4" />
      </div>
    </div>

    <div
      v-else-if="messages.length === 0"
      class="flex flex-1 flex-col items-center justify-center gap-2 text-muted-foreground"
    >
      <MessageSquare class="size-8 opacity-40" />
      <p class="text-sm">{{ t('chat.emptyHint') }}</p>
    </div>

    <VirtualList
      v-else
      :items="messages"
      :item-key="keyOfMessage"
      :estimate-size="220"
      follow-latest
      class="flex-1"
    >
      <template #default="{ item: message, index }">
        <div class="mx-auto w-full max-w-3xl px-4 pb-6" :class="index === 0 ? 'pt-6' : ''">
          <!-- 用户消息只做纯文本气泡，不参与 Markdown 流式渲染 -->
          <div v-if="message.role === 'user'" class="flex justify-end">
            <div
              class="max-w-[80%] whitespace-pre-wrap rounded-2xl bg-primary px-4 py-2.5 text-sm leading-relaxed text-primary-foreground"
            >
              {{ message.content }}
            </div>
          </div>

          <div v-else class="min-w-0 text-sm leading-relaxed">
            <!-- Agent trace：思考 / 工具调用 / 结果，状态由事件流驱动 -->
            <AgentTrace
              :steps="message.steps"
              :phase="message.phase"
              :started-at="message.startedAt"
              :duration-ms="message.durationMs"
            />

            <MarkdownRender
              v-if="message.content"
              mode="chat"
              :content="message.content"
              :final="message.status === 'done' || message.status === 'failed'"
              :is-dark="isDark"
              :typewriter="message.status === 'streaming'"
              :code-block-props="codeBlockProps"
              smooth-streaming="auto"
              :max-live-nodes="0"
              :batch-rendering="true"
              :render-batch-size="16"
              :render-batch-delay="8"
              :render-batch-budget-ms="4"
              :fade="false"
            />

            <!-- 失败留在原地：toast 会消失，这里可以回看原因 -->
            <div
              v-if="message.status === 'failed'"
              class="mt-2 flex items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/5 px-3 py-2.5 text-destructive"
            >
              <AlertCircle class="mt-0.5 size-4 shrink-0" />
              <span class="min-w-0">{{ message.error }}</span>
            </div>

            <!-- token 用量：每次模型请求结束就更新，历史会话从库里读回来 -->
            <UsageBar :usage="message.usage" :context="message.context" />
          </div>
        </div>
      </template>
    </VirtualList>

    <form class="shrink-0 border-t border-border p-3" @submit.prevent="sendMessage">
      <div class="mx-auto flex max-w-3xl items-end gap-2">
        <textarea
          v-model="inputPrompt"
          rows="1"
          :placeholder="t('chat.inputPlaceholder')"
          class="max-h-40 min-h-10 flex-1 resize-none rounded-xl border border-input bg-background px-3 py-2.5 text-sm outline-none focus:ring-2 focus:ring-ring"
          @keydown.enter.exact.prevent="sendMessage"
        />
        <Button
          v-if="isSending"
          type="button"
          variant="destructive"
          size="icon"
          title="停止生成"
          @click="stopStreaming"
        >
          <Square class="size-3.5 fill-current" />
        </Button>
        <Button v-else type="submit" size="icon" :disabled="!inputPrompt.trim()">
          <Send class="size-4" />
        </Button>
      </div>
    </form>
  </div>
</template>
