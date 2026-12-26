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
  BookOpen,
  Check,
  ChevronDown,
  ChevronRight,
  Code2,
  FastForward,
  FileText,
  Flag,
  GraduationCap,
  History,
  Lightbulb,
  Loader2,
  MessageSquareText,
  Plus,
  Sparkles,
} from 'lucide-vue-next'
import type { StudyHeaderActionsSlotContext } from '../contracts/slots'
import { PluginSlot } from '@kiriyama-agent/remote-sdk/ui'
import type { AgentFileChange } from '@agent/tools'
import type { AgentPrompt } from '../services/agentTurn'
import type { AgentMessage } from '../stores/agentChatStore'
import { useAgentChatStore } from '../stores/agentChatStore'
import ChatComposer from './chat/ChatComposer.vue'
import AttachmentPreview from './chat/AttachmentPreview.vue'
import InterviewProgressBar from './interview/InterviewProgressBar.vue'
import InterviewSetupCard from './interview/InterviewSetupCard.vue'
import StudyCurriculumCard from './study/StudyCurriculumCard.vue'
import StudyKnowledgeMap from './study/StudyKnowledgeMap.vue'

const props = defineProps<{ filePath?: string; fileName?: string; theme?: 'light' | 'dark' }>()

const emit = defineEmits<{
  fileChanged: [change: AgentFileChange]
  workspaceChanged: []
  openFile: [filePath: string]
}>()

const { t } = useI18n()
const store = useAgentChatStore()
const {
  messages,
  isRunning,
  conversations,
  activeId,
  loadingHistory,
  historyError,
  studyState,
  interviewState,
} = storeToRefs(store)

const composer = ref<InstanceType<typeof ChatComposer>>()
const studyMapExpanded = ref(true)
const isDark = computed(() => globalStore.theme === 'dark')
const codeBlockProps = { theme: { light: 'vitesse-light', dark: 'vitesse-dark' } }
const keyOfMessage = (message: AgentMessage) => message.id

const studyProgress = computed(() => {
  const s = studyState.value
  if (!s || s.units.length === 0) return null
  const active = s.units[s.currentUnitIndex] ?? null
  const mastered = s.units.filter((u) => u.mastery === 'mastered').length
  const total = s.units.filter((u) => u.mastery !== 'skipped').length
  return { state: s, active, mastered, total }
})

function sendStudyAction(actionTag: string, displayPrompt?: string) {
  if (isRunning.value) return
  const text = displayPrompt ? `[STUDY_ACTION:${actionTag}] ${displayPrompt}` : `[STUDY_ACTION:${actionTag}]`
  onSubmit({
    text,
    mode: 'study',
    references: [],
    attachments: [],
  })
}

function sendInterviewAction(actionTag: 'submit_code' | 'hint' | 'skip' | 'finish', displayPrompt: string) {
  if (isRunning.value) return
  onSubmit({
    text: `[INTERVIEW_ACTION:${actionTag}] ${displayPrompt}`,
    mode: 'interview',
    references: [],
    attachments: [],
  })
}

const studyHeaderSlotContext = computed<StudyHeaderActionsSlotContext | null>(() => {
  const progress = studyProgress.value
  if (!progress) return null
  return {
    disabled: isRunning.value,
    learningObjective: progress.state.learningObjective,
    graph: progress.state.graph,
    units: progress.state.units,
    activeUnitId: progress.active?.id ?? null,
    submitPrompt(text: string) {
      if (isRunning.value) return
      onSubmit({
        text,
        mode: 'study',
        references: [],
        attachments: [],
      })
    },
  }
})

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
  <div class="flex min-h-0 flex-1 flex-col overflow-hidden bg-background [contain:layout_style]">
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

    <!-- Study 模式顶部知识图谱与进度条（跨回合持久恢复、支持点击节点跳转与一键同步到 OpenPencil） -->
    <div
      v-if="studyProgress"
      class="shrink-0 border-b border-border/80 bg-muted/20 px-3 py-2"
    >
      <div class="flex items-center gap-2">
        <button
          type="button"
          class="flex min-w-0 flex-1 cursor-pointer items-center gap-1.5 text-start"
          @click="studyMapExpanded = !studyMapExpanded"
        >
          <ChevronDown v-if="studyMapExpanded" class="size-3.5 shrink-0 text-muted-foreground" />
          <ChevronRight v-else class="size-3.5 shrink-0 text-muted-foreground" />
          <GraduationCap class="size-3.5 shrink-0 text-primary" />
          <span class="truncate text-[11.5px] font-medium text-foreground">
            {{ studyProgress.state.learningObjective }}
          </span>
        </button>

        <span class="shrink-0 rounded-full bg-primary/10 px-2 py-0.5 font-mono text-[10px] font-medium text-primary">
          {{ studyProgress.mastered }}/{{ studyProgress.total }}
        </span>

        <!-- 可扩展 Study 顶部操作插槽（由外部插件按需挂载，Agent 本身不感知任何具体画布/外部应用） -->
        <PluginSlot
          v-if="studyHeaderSlotContext"
          slot="study:header-actions"
          app-id="remote-agent"
          :context="studyHeaderSlotContext"
        />
      </div>

      <div v-if="studyMapExpanded" class="mt-2">
        <StudyKnowledgeMap
          :graph="studyProgress.state.graph"
          :units="studyProgress.state.units"
          :active-unit-id="studyProgress.active?.id ?? null"
          :interactive="!isRunning"
          @select-unit="(unitId) => sendStudyAction(`jump:${unitId}`, `跳转到单元 ${unitId}`)"
        />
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
      :overscan="8"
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

              <StudyCurriculumCard
                v-if="message.studyPlan"
                :plan="message.studyPlan"
                :decision="message.studyPlanDecision"
                :submitting="message.submittingStudyPlan"
                @decide="(decision) => store.decideStudyPlan(message.id, decision)"
              />

              <InterviewSetupCard
                v-if="message.interviewSetup"
                :setup="message.interviewSetup"
                :decision="message.interviewSetupDecision"
                :submitting="message.submittingInterviewSetup"
                @decide="(decision) => store.decideInterviewSetup(message.id, decision)"
              />

              <div
                v-if="message.content"
                class="agent-markdown-host"
                :class="{ 'agent-markdown-settled': message.status === 'done' || message.status === 'failed' }"
              >
                <MarkdownRender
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
              </div>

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

    <!-- Study 模式脚手架快捷动作条 -->
    <div
      v-if="store.mode === 'study' && studyProgress && studyProgress.state.phase === 'learning'"
      class="flex shrink-0 flex-wrap items-center gap-1.5 border-t border-border/60 bg-muted/15 px-3 py-1.5"
    >
      <span class="inline-flex items-center gap-1 text-[10.5px] text-muted-foreground">
        <BookOpen class="size-3 text-primary" />
        <span class="max-w-[140px] truncate">{{ studyProgress.active?.concept ?? '学习中' }}</span>
      </span>
      <div class="ms-auto flex flex-wrap items-center gap-1">
        <button
          type="button"
          :disabled="isRunning"
          class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-foreground/85 transition-colors hover:border-primary/40 hover:text-primary disabled:opacity-45"
          @click="sendStudyAction('hint', '给个提示')"
        >
          <Lightbulb class="size-3" />
          <span>给个提示</span>
        </button>
        <button
          type="button"
          :disabled="isRunning"
          class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-foreground/85 transition-colors hover:border-primary/40 hover:text-primary disabled:opacity-45"
          @click="sendStudyAction('source', '结合源码讲解')"
        >
          <Code2 class="size-3" />
          <span>看源码</span>
        </button>
        <button
          type="button"
          :disabled="isRunning"
          class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-foreground/85 transition-colors hover:border-primary/40 hover:text-primary disabled:opacity-45"
          @click="sendStudyAction('advance', '我已掌握，下一节')"
        >
          <FastForward class="size-3" />
          <span>下一节</span>
        </button>
        <button
          type="button"
          :disabled="isRunning"
          class="inline-flex h-6 cursor-pointer items-center gap-1 rounded-md border border-border bg-card px-2 text-[10.5px] text-muted-foreground transition-colors hover:border-primary/40 hover:text-foreground disabled:opacity-45"
          @click="sendStudyAction('finish', '结束并生成复盘总结')"
        >
          <Flag class="size-3" />
          <span>结束总结</span>
        </button>
      </div>
    </div>

    <!-- Interview 模式进度与交互动作条 -->
    <InterviewProgressBar
      v-if="store.mode === 'interview' && interviewState && interviewState.phase === 'interviewing'"
      :state="interviewState"
      :disabled="isRunning"
      @action="sendInterviewAction"
      @open-file="(path) => emit('openFile', path)"
    />

    <ChatComposer
      ref="composer"
      v-model:mode="store.mode"
      :disabled="isRunning"
      @submit="onSubmit"
      @stop="store.stop()"
    />
  </div>
</template>
