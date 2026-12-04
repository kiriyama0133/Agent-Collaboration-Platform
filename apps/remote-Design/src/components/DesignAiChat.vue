<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import {
  AgentTrace,
  Button,
  VirtualList,
  type AgentPhase,
  type AgentStep,
} from '@agent/design-system'
import { MarkdownRender } from '@agent/design-system/markdown'
import { globalStore } from '@agent/app-state'
import { AlertCircle, Plus, Send, Sparkles, Square } from 'lucide-vue-next'
import { useDesignStore } from '../stores/designStore'
import { describeDesignAgentError, runDesignAgentTurn } from '../services/designAgentSession'

interface DesignMessage {
  id: string
  role: 'user' | 'assistant'
  content: string
  status: 'streaming' | 'done' | 'failed'
  phase: AgentPhase
  steps: AgentStep[]
  startedAt: number
  durationMs?: number
  error?: string
}

const store = useDesignStore()
const isDark = computed(() => globalStore.theme === 'dark')
const codeBlockProps = { theme: { light: 'vitesse-light', dark: 'vitesse-dark' } }

const messages = ref<DesignMessage[]>([])
const conversationId = ref<string | null>(null)
const draft = ref('')
const isRunning = ref(false)
let activeAbort: AbortController | null = null

function stopTurn() {
  activeAbort?.abort()
}

const suggestions = [
  '查看当前画布上有哪些图层',
  '画一个紫色渐变圆角图标卡片并配上标题',
  '把当前画布导出为干净的 SVG 代码',
]

const keyOfMessage = (message: DesignMessage) => message.id

// 切换画布实例时开启新的独立对话上下文
watch(
  () => store.activeCanvasId,
  () => {
    if (isRunning.value) return
    messages.value = []
    conversationId.value = null
  }
)

function startNewChat() {
  if (isRunning.value) return
  messages.value = []
  conversationId.value = null
}

async function submit(promptText?: string) {
  const text = (promptText ?? draft.value).trim()
  if (!text || isRunning.value) return
  const canvas = store.activeCanvas
  if (!canvas) return

  draft.value = ''
  const now = Date.now()
  messages.value.push({
    id: crypto.randomUUID(),
    role: 'user',
    content: text,
    status: 'done',
    phase: 'finished',
    steps: [],
    startedAt: now,
  })

  const assistant: DesignMessage = {
    id: crypto.randomUUID(),
    role: 'assistant',
    content: '',
    status: 'streaming',
    phase: 'thinking',
    steps: [],
    startedAt: now,
  }
  messages.value.push(assistant)
  const reactiveAssistant = messages.value[messages.value.length - 1]
  const controller = new AbortController()
  activeAbort = controller
  isRunning.value = true

  try {
    const nextConversationId = await runDesignAgentTurn(
      canvas.id,
      canvas.name,
      conversationId.value,
      text,
      {
        thoughtStart(thought) {
          reactiveAssistant.phase = 'thinking'
          reactiveAssistant.steps.push({
            id: crypto.randomUUID(),
            kind: 'thought',
            content: thought,
            status: 'running',
          })
        },
        thoughtDelta(chunk) {
          const last = reactiveAssistant.steps.at(-1)
          if (last && last.kind === 'thought') {
            last.content = `${last.content}${chunk}`
          }
        },
        toolStart(callId, name, args) {
          reactiveAssistant.phase = 'tool_running'
          reactiveAssistant.steps.push({
            id: callId || crypto.randomUUID(),
            kind: 'tool',
            content: '',
            toolName: name,
            args,
            status: 'running',
          })
        },
        toolResult(callId, result, failed, images) {
          const step = reactiveAssistant.steps.find((item) => item.id === callId)
          if (step) {
            step.result = result
            step.status = failed ? 'failed' : 'completed'
            if (images?.length) step.images = images
          }
        },
        delta(chunk) {
          reactiveAssistant.phase = 'generating'
          reactiveAssistant.content += chunk
        },
      },
      controller.signal
    )

    if (nextConversationId) conversationId.value = nextConversationId
    reactiveAssistant.status = 'done'
    reactiveAssistant.phase = 'finished'
  } catch (error) {
    if (controller.signal.aborted) {
      reactiveAssistant.status = 'done'
      reactiveAssistant.phase = 'finished'
    } else {
      reactiveAssistant.status = 'failed'
      reactiveAssistant.phase = 'error'
      reactiveAssistant.error = describeDesignAgentError(error)
    }
  } finally {
    if (activeAbort === controller) activeAbort = null
    for (const step of reactiveAssistant.steps) {
      if (step.status === 'running') step.status = 'completed'
    }
    reactiveAssistant.durationMs = Date.now() - reactiveAssistant.startedAt
    isRunning.value = false
  }
}
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col overflow-hidden">
    <div class="flex h-8 shrink-0 items-center justify-between border-b border-border/60 px-3">
      <div class="flex items-center gap-1.5 text-[11px] font-semibold text-foreground">
        <Sparkles class="size-3.5 text-primary" />
        <span>Design Agent</span>
      </div>
      <button
        type="button"
        class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground disabled:opacity-40"
        :disabled="isRunning"
        title="新对话"
        @click="startNewChat"
      >
        <Plus class="size-3.5" />
      </button>
    </div>

    <!-- 空状态 -->
    <div
      v-if="messages.length === 0"
      class="flex min-h-0 flex-1 flex-col overflow-x-hidden overflow-y-auto px-3 text-center"
    >
      <div class="my-auto flex flex-col items-center gap-2 py-4">
        <div class="flex size-9 shrink-0 items-center justify-center rounded-2xl bg-primary/10 text-primary">
          <Sparkles class="size-4 shrink-0" />
        </div>
        <p class="text-xs font-semibold text-foreground">让 AI 直接绘制画布</p>
        <p class="text-[11px] leading-relaxed text-muted-foreground">
          已接入 8 个 OpenPencil 工具与按需风格指南（SaaS / 工作台 / 品牌展示 / 线框），支持三阶段绘制、布局体检与视觉自检。
        </p>

        <div class="mt-1 flex w-full flex-col gap-1.5">
          <button
            v-for="item in suggestions"
            :key="item"
            type="button"
            class="cursor-pointer rounded-lg border border-border bg-background px-2.5 py-1.5 text-left text-[11px] text-foreground/85 transition-colors hover:border-primary/40 hover:bg-accent/50"
            @click="submit(item)"
          >
            {{ item }}
          </button>
        </div>
      </div>
    </div>

    <!-- 对话消息流 -->
    <VirtualList
      v-else
      :items="messages"
      :item-key="keyOfMessage"
      :estimate-size="120"
      follow-latest
      class="min-h-0 flex-1"
    >
      <template #default="{ item: message, index }">
        <div class="px-2.5 pb-3" :class="index === 0 ? 'pt-2.5' : ''">
          <div v-if="message.role === 'user'" class="flex justify-end">
            <div
              class="max-w-[90%] whitespace-pre-wrap rounded-2xl rounded-br-sm bg-primary px-2.5 py-1.5 text-xs leading-relaxed text-primary-foreground"
            >
              {{ message.content }}
            </div>
          </div>

          <div v-else class="min-w-0 space-y-1.5 text-xs leading-relaxed">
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
              :typewriter="message.status === 'streaming'"
              :code-block-props="codeBlockProps"
              smooth-streaming="auto"
              :fade="false"
            />

            <div
              v-if="message.status === 'failed'"
              class="flex items-start gap-1.5 rounded-lg border border-destructive/30 bg-destructive/5 px-2 py-1.5 text-[11px] text-destructive"
            >
              <AlertCircle class="mt-0.5 size-3.5 shrink-0" />
              <span class="min-w-0 break-words">{{ message.error }}</span>
            </div>
          </div>
        </div>
      </template>
    </VirtualList>

    <!-- 底部输入框 -->
    <form class="shrink-0 border-t border-border/70 p-2" @submit.prevent="submit()">
      <div class="flex items-end gap-1.5 rounded-xl border border-border bg-background p-1.5 focus-within:border-primary/60">
        <textarea
          v-model="draft"
          rows="2"
          :disabled="isRunning"
          placeholder="描述想绘制的图形、图标或修改..."
          class="max-h-24 min-h-8 flex-1 resize-none bg-transparent px-1 text-xs text-foreground outline-none placeholder:text-muted-foreground/70"
          @keydown.enter.exact.prevent="submit()"
        />
        <Button
          v-if="isRunning"
          type="button"
          variant="destructive"
          size="icon"
          class="h-7 w-7 shrink-0"
          title="停止生成"
          @click="stopTurn"
        >
          <Square class="size-3 fill-current" />
        </Button>
        <Button v-else type="submit" size="icon" class="h-7 w-7 shrink-0" :disabled="!draft.trim()">
          <Send class="size-3.5" />
        </Button>
      </div>
    </form>
  </div>
</template>
