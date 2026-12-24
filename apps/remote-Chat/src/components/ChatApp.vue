<script setup lang="ts">
import { computed, ref } from 'vue'
import { AgentTrace, Skeleton, VirtualList } from '@agent/design-system'
import { MarkdownRender } from '@agent/design-system/markdown'
import { useI18n } from '@agent/locales'
import {
  AlertCircle,
  Loader2,
  MessageSquareText,
  Plus,
  Sparkles,
} from 'lucide-vue-next'
import { createRemoteTaskReporter, useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { globalStore } from '@agent/app-state'
import { useChatStore, type ChatMessage } from '../stores/chatStore'
import { useChatSession } from '../composables/useChatSession'
import { useConversationSync } from '../composables/useConversationSync'
import { useDraftPersistence } from '../composables/useDraftPersistence'
import AttachmentPreview from './chat/AttachmentPreview.vue'
import ChatComposer, { type ChatSubmitPayload } from './chat/ChatComposer.vue'
import ChatQuestionToc from './chat/ChatQuestionToc.vue'
import UsageBar from './trace/UsageBar.vue'

const { t } = useI18n()
useChatStore().bindTaskReporter(createRemoteTaskReporter(useRemoteHost(), { appLabel: 'Chat' }))
const {
  messages,
  inputPrompt,
  isSending,
  isLoadingMessages,
  activeConversation,
  createConversation,
  sendMessage,
  stopStreaming,
} = useChatSession()

useConversationSync()
useDraftPersistence(inputPrompt)

const composerRef = ref<InstanceType<typeof ChatComposer>>()
const virtualListRef = ref<{ scrollToIndex(index: number): void } | null>(null)
const activeTocMessageId = ref<string | null>(null)
const isDark = computed(() => globalStore.theme === 'dark')

function handleTocJump(messageIndex: number, messageId: string) {
  activeTocMessageId.value = messageId
  virtualListRef.value?.scrollToIndex(messageIndex)
}

const codeBlockProps = { theme: { light: 'vitesse-light', dark: 'vitesse-dark' } }

const suggestions = computed(() => [
  t('chat.suggest.plan'),
  t('chat.suggest.debug'),
  t('chat.suggest.summarize'),
])

const keyOfMessage = (message: ChatMessage) => message.id

function handleSubmit(payload: ChatSubmitPayload) {
  void sendMessage(payload)
}
</script>

<template>
  <div class="flex h-full w-full flex-col overflow-hidden bg-background text-foreground">
    <!-- 顶部会话栏 -->
    <header class="flex h-10 shrink-0 items-center gap-2 border-b border-border px-4">
      <Sparkles class="size-3.5 shrink-0 text-primary" />
      <h2 class="truncate text-[13px] font-semibold text-foreground">
        {{ activeConversation?.title || t('chat.newConversation') }}
      </h2>

      <div class="ms-auto flex items-center gap-1.5">
        <span
          v-if="isSending"
          class="flex items-center gap-1 rounded-full bg-accent/70 px-2 py-0.5 text-[11px] text-accent-foreground"
        >
          <Loader2 class="size-2.5 animate-spin" />
          {{ t('chat.streaming') }}
        </span>

        <button
          type="button"
          class="flex size-7 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40"
          :disabled="isSending"
          :title="t('chat.newConversation')"
          @click="void createConversation()"
        >
          <Plus class="size-4" />
        </button>
      </div>
    </header>

    <!-- 切换会话骨架屏 -->
    <div
      v-if="isLoadingMessages"
      class="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-6 overflow-y-auto px-5 py-6"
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

    <!-- 空状态：柔和徽章 + 快捷示例提问卡片 -->
    <div
      v-else-if="messages.length === 0"
      class="flex min-h-0 flex-1 flex-col overflow-x-hidden overflow-y-auto px-6 text-center"
    >
      <div class="my-auto flex w-full flex-col items-center gap-2.5 py-6">
        <div class="flex size-11 shrink-0 items-center justify-center rounded-2xl bg-accent text-accent-foreground">
          <MessageSquareText class="size-5 shrink-0" />
        </div>
        <p class="text-sm font-semibold text-foreground">{{ t('chat.emptyTitle') }}</p>
        <p class="max-w-sm text-xs leading-relaxed text-muted-foreground">
          {{ t('chat.emptyHint') }}
        </p>

        <div class="mt-2 flex w-full max-w-md shrink-0 flex-col gap-2">
          <button
            v-for="suggestion in suggestions"
            :key="suggestion"
            type="button"
            class="cursor-pointer rounded-xl border border-border bg-card px-3.5 py-2.5 text-start text-xs text-foreground/85 transition-colors hover:border-ring/40 hover:bg-accent/40"
            @click="composerRef?.fill(suggestion)"
          >
            {{ suggestion }}
          </button>
        </div>
      </div>
    </div>

    <!-- 消息流 + 右侧最近 10 条提问目录（Ark TOC） -->
    <div v-else class="flex min-h-0 flex-1 overflow-hidden">
      <VirtualList
        ref="virtualListRef"
        :items="messages"
        :item-key="keyOfMessage"
        :estimate-size="200"
        follow-latest
        class="min-h-0 flex-1"
      >
        <template #default="{ item: message, index }">
          <div class="mx-auto w-full max-w-3xl px-4 pb-5" :class="index === 0 ? 'pt-5' : ''">
            <!-- 用户消息：图片缩略图 + 右下微收角气泡 -->
            <div v-if="message.role === 'user'" class="flex flex-col items-end gap-1.5">
              <div v-if="message.attachments?.length" class="flex max-w-[82%] flex-wrap justify-end gap-1.5">
                <AttachmentPreview
                  v-for="(attachment, attIdx) in message.attachments"
                  :key="`${attachment.name}-${attIdx}`"
                  :attachment="attachment"
                  size="md"
                />
              </div>

              <div
                v-if="message.content"
                class="max-w-[82%] whitespace-pre-wrap rounded-2xl rounded-br-md bg-primary px-3.5 py-2 text-[13.5px] leading-relaxed text-primary-foreground shadow-xs"
              >
                {{ message.content }}
              </div>
            </div>

            <!-- 助手消息：左侧头像徽章 + AgentTrace + Markdown + 用量条 -->
            <div v-else class="flex gap-2.5">
              <div
                class="mt-0.5 flex size-7 shrink-0 items-center justify-center rounded-full bg-accent text-accent-foreground"
              >
                <Sparkles class="size-3.5" />
              </div>

              <div class="min-w-0 flex-1 text-[13.5px] leading-relaxed">
                <AgentTrace
                  :steps="message.steps"
                  :phase="message.phase"
                  :started-at="message.startedAt"
                  :duration-ms="message.durationMs"
                  :theme="isDark ? 'dark' : 'light'"
                />

                <MarkdownRender
                  v-if="message.content"
                  mode="chat"
                  :content="message.content"
                  :final="message.status === 'done' || message.status === 'failed'"
                  :is-dark="isDark"
                  :typewriter="false"
                  :smooth-streaming="false"
                  :parse-coalesce-ms="32"
                  :code-block-props="codeBlockProps"
                  node-virtual="auto"
                  :max-live-nodes="120"
                  :live-node-buffer="24"
                  :viewport-priority="true"
                  :defer-nodes-until-visible="true"
                  :batch-rendering="true"
                  :render-batch-size="24"
                  :render-batch-delay="16"
                  :render-batch-budget-ms="4"
                  :fade="false"
                />

                <div
                  v-if="message.status === 'failed'"
                  class="mt-2 flex items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/5 px-3 py-2 text-xs text-destructive"
                >
                  <AlertCircle class="mt-0.5 size-4 shrink-0" />
                  <span class="min-w-0 break-words">{{ message.error }}</span>
                </div>

                <UsageBar :usage="message.usage" :context="message.context" />
              </div>
            </div>
          </div>
        </template>
      </VirtualList>

      <ChatQuestionToc
        :messages="messages"
        :active-message-id="activeTocMessageId"
        @jump="handleTocJump"
      />
    </div>

    <ChatComposer
      ref="composerRef"
      v-model="inputPrompt"
      :disabled="isSending"
      @submit="handleSubmit"
      @stop="stopStreaming"
    />
  </div>
</template>
