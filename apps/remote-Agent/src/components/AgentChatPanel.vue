<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import {
  AgentTrace,
  Dropdown,
  PlanApprovalCard,
  Skeleton,
  VirtualList,
  type DropdownItem,
} from '@agent/design-system'
import { MarkdownRender } from '@agent/design-system/markdown'
import { useI18n } from '@agent/locales'
import { globalStore } from '@agent/app-state'
import {
  AlertCircle,
  Blocks,
  Check,
  FileText,
  History,
  Loader2,
  MessageSquareText,
  Plus,
  Sparkles,
} from 'lucide-vue-next'
import type { AgentFileChange } from '@agent/tools'
import type { AgentPrompt } from '../services/agentTurn'
import type { AgentMessage } from '../stores/agentChatStore'
import { useAgentChatStore } from '../stores/agentChatStore'
import ChatComposer from './chat/ChatComposer.vue'
import AttachmentPreview from './chat/AttachmentPreview.vue'

const props = defineProps<{ filePath?: string; fileName?: string; theme?: 'light' | 'dark' }>()

const emit = defineEmits<{ fileChanged: [change: AgentFileChange]; workspaceChanged: [] }>()

const { t } = useI18n()
const store = useAgentChatStore()
const { messages, isRunning, conversations, activeId, loadingHistory, historyError } = storeToRefs(store)

const composer = ref<InstanceType<typeof ChatComposer>>()
const isDark = computed(() => globalStore.theme === 'dark')
const codeBlockProps = { theme: { light: 'vitesse-light', dark: 'vitesse-dark' } }
const keyOfMessage = (message: AgentMessage) => message.id

/** 空状态里的示例：点一下就填进输入框，比只写一句「你可以问我」有用 */
const suggestions = computed(() => [
  t('agent.chat.suggest.files'),
  t('agent.chat.suggest.page'),
  t('agent.chat.suggest.refactor'),
])

const headerButton =
  'flex size-6 shrink-0 cursor-pointer items-center justify-center rounded text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40'

/** 会话是项目内的，列表由后端按项目（AgentId）过滤，前端不再自己筛 */
const historyItems = computed<DropdownItem[]>(() => {
  const head: DropdownItem = { value: 'new', label: t('agent.chat.new') }

  if (conversations.value.length === 0) {
    return [head, { value: 'empty', label: t('agent.chat.historyEmpty'), disabled: true, separatorBefore: true }]
  }

  return [
    head,
    ...conversations.value.map<DropdownItem>((item, index) => ({
      value: item.id,
      label: item.title,
      icon: item.id === activeId.value ? Check : undefined,
      separatorBefore: index === 0,
    })),
  ]
})

function onHistorySelect(value: string) {
  if (value === 'new') store.startNew()
  else if (value !== 'empty') void store.open(value)
}

function onSubmit(prompt: AgentPrompt) {
  void store.send(
    prompt,
    { filePath: props.filePath, fileName: props.fileName },
    (change) => emit('fileChanged', change),
    () => emit('workspaceChanged')
  )
}

function nameOf(path: string) {
  return path.slice(path.lastIndexOf('/') + 1)
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col overflow-hidden bg-background">
    <div class="flex h-9 shrink-0 items-center gap-2 border-b border-border px-3">
      <Sparkles class="size-3.5 shrink-0 text-muted-foreground" />
      <span class="text-[11px] font-medium tracking-wide text-muted-foreground uppercase">
        {{ t('agent.chat.title') }}
      </span>
      <span v-if="fileName" class="truncate text-[11px] text-muted-foreground/70">{{ fileName }}</span>

      <div class="ms-auto flex items-center gap-0.5">
        <span
          v-if="isRunning"
          class="me-1 flex items-center gap-1 rounded-full bg-accent/60 px-1.5 py-0.5 text-[10.5px] text-accent-foreground"
        >
          <Loader2 class="size-2.5 animate-spin" />
          {{ t('agent.chat.working') }}
        </span>
        <Dropdown :items="historyItems" content-class="max-h-80 overflow-auto" @select="onHistorySelect">
          <template #trigger>
            <button type="button" :class="headerButton" :title="t('agent.chat.history')">
              <History class="size-3.5" />
            </button>
          </template>
        </Dropdown>
        <button
          type="button"
          :class="headerButton"
          :disabled="isRunning"
          :title="t('agent.chat.new')"
          @click="store.startNew()"
        >
          <Plus class="size-3.5" />
        </button>
      </div>
    </div>

    <div
      v-if="messages.length === 0"
      class="flex min-h-0 flex-1 flex-col overflow-x-hidden overflow-y-auto px-6 text-center"
    >
      <div class="my-auto flex w-full flex-col items-center gap-2 py-4">
        <template v-if="loadingHistory">
          <Skeleton class="h-3 w-40" />
          <Skeleton class="h-3 w-28" />
        </template>
        <template v-else>
          <div class="flex size-9 shrink-0 items-center justify-center rounded-2xl bg-accent text-accent-foreground">
            <MessageSquareText class="size-4 shrink-0" />
          </div>
          <p class="text-[13px] font-medium text-foreground">{{ t('agent.chat.emptyTitle') }}</p>
          <p v-if="historyError" class="text-[11.5px] text-destructive">{{ t('agent.chat.loadFailed') }}</p>
          <p v-else class="max-w-[240px] text-[11.5px] leading-relaxed text-muted-foreground">
            {{ t('agent.chat.empty') }}
          </p>

          <div class="mt-1.5 flex w-full max-w-[268px] shrink-0 flex-col gap-1.5">
            <button
              v-for="suggestion in suggestions"
              :key="suggestion"
              type="button"
              class="cursor-pointer rounded-lg border border-border bg-card px-2.5 py-1.5 text-start text-[11.5px] text-foreground/80 transition-colors hover:border-ring/40 hover:bg-accent/40"
              @click="composer?.fill(suggestion)"
            >
              {{ suggestion }}
            </button>
          </div>
        </template>
      </div>
    </div>

    <VirtualList
      v-else
      :items="messages"
      :item-key="keyOfMessage"
      :estimate-size="160"
      follow-latest
      class="min-h-0 flex-1"
    >
      <template #default="{ item: message, index }">
        <div class="px-3 pb-4" :class="index === 0 ? 'pt-3' : ''">
          <div v-if="message.role === 'user'" class="flex flex-col items-end gap-1">
            <div v-if="message.attachments?.length" class="flex max-w-[85%] flex-wrap justify-end gap-1.5">
              <AttachmentPreview
                v-for="(attachment, index) in message.attachments"
                :key="`${attachment.name}-${index}`"
                :attachment="attachment"
                size="md"
              />
            </div>
            <div
              v-if="message.content"
              class="max-w-[85%] whitespace-pre-wrap rounded-2xl rounded-br-md bg-primary px-3 py-1.5 text-[13px] leading-relaxed text-primary-foreground shadow-xs"
            >
              {{ message.content }}
            </div>
            <div
              v-if="message.references?.length || message.pluginContributions?.length"
              class="flex max-w-[85%] flex-wrap justify-end gap-1"
            >
              <span
                v-for="item in message.pluginContributions"
                :key="item.id"
                class="inline-flex max-w-[180px] items-center gap-1 rounded-md border border-primary/30 bg-primary/10 px-1.5 py-0.5 text-[10.5px] text-primary"
                :title="item.tooltip ?? item.label"
              >
                <Blocks class="size-2.5 shrink-0" />
                <span class="truncate">{{ item.label }}</span>
              </span>
              <span
                v-for="path in message.references"
                :key="path"
                class="inline-flex max-w-[168px] items-center gap-1 rounded-md border border-border bg-muted/60 px-1.5 py-0.5 text-[10.5px] text-muted-foreground"
                :title="path"
              >
                <FileText class="size-2.5 shrink-0" />
                <span class="truncate">{{ nameOf(path) }}</span>
              </span>
            </div>
          </div>

          <div v-else class="flex gap-2">
            <div
              class="mt-0.5 flex size-6 shrink-0 items-center justify-center rounded-full bg-accent text-accent-foreground"
            >
              <Sparkles class="size-3" />
            </div>

            <div class="min-w-0 flex-1 text-[13px] leading-relaxed">
              <AgentTrace
                :steps="message.steps"
                :phase="message.phase"
                :started-at="message.startedAt"
                :duration-ms="message.durationMs"
                :theme="theme"
              />

              <PlanApprovalCard
                v-if="message.plan"
                :plan="message.plan"
                :decision="message.planDecision"
                :submitting="message.submittingPlan"
                @decide="(decision) => store.decidePlan(message.id, decision)"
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
                class="mt-2 flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/5 px-2.5 py-2 text-destructive"
              >
                <AlertCircle class="mt-0.5 size-3.5 shrink-0" />
                <span class="min-w-0">{{ message.error }}</span>
              </div>
            </div>
          </div>
        </div>
      </template>
    </VirtualList>

    <ChatComposer
      ref="composer"
      v-model:mode="store.mode"
      :disabled="isRunning"
      @submit="onSubmit"
      @stop="store.stop()"
    />
  </div>
</template>
