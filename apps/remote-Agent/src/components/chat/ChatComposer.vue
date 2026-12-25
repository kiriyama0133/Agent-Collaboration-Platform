<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import type { ChatAttachmentDto } from '@kiriyama-agent/remote-sdk'
import { PluginSlot } from '@kiriyama-agent/remote-sdk/ui'
import type { MafAgentMode } from '../../contracts/maf'
import type { ComposerToolbarSlotContext, PluginPromptContribution } from '../../contracts/slots'
import { ArkPopover, toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { AtSign, Blocks, ClipboardCheck, FileText, GraduationCap, ListChecks, SendHorizontal, Sparkles, Square, X } from 'lucide-vue-next'
import { matchMentions, useFileMentions, type MentionFile } from '../../composables/useFileMentions'
import { fileToAttachment, MAX_ATTACHMENTS } from '../../services/images'
import type { AgentPrompt } from '../../services/agentTurn'
import AttachmentPreview from './AttachmentPreview.vue'
import MentionMenu from './MentionMenu.vue'

const props = withDefaults(defineProps<{ disabled?: boolean; placeholder?: string }>(), { disabled: false })
const mode = defineModel<MafAgentMode>('mode', { default: 'agent' })
const emit = defineEmits<{ submit: [prompt: AgentPrompt]; stop: [] }>()

const { t } = useI18n()
const { files, loading, ensure, invalidate } = useFileMentions()

const draft = ref('')
const references = ref<MentionFile[]>([])
const pluginContributions = ref<PluginPromptContribution[]>([])
const attachments = ref<ChatAttachmentDto[]>([])
const textarea = ref<HTMLTextAreaElement>()

const menuOpen = ref(false)
const query = ref('')
const active = ref(0)

const positioning = { placement: 'top-start' as const, gutter: 6, sameWidth: true }

const matches = computed(() => matchMentions(files.value, query.value))
const canSend = computed(
  () =>
    !props.disabled &&
    (draft.value.trim().length > 0 ||
      attachments.value.length > 0 ||
      pluginContributions.value.length > 0)
)

const composerToolbarContext = computed<ComposerToolbarSlotContext>(() => ({
  disabled: props.disabled,
  contributions: pluginContributions.value,
  upsertContribution(item) {
    const idx = pluginContributions.value.findIndex((entry) => entry.id === item.id)
    if (idx >= 0) {
      pluginContributions.value.splice(idx, 1, item)
    } else {
      pluginContributions.value.push(item)
    }
    textarea.value?.focus()
  },
  removeContribution(id) {
    pluginContributions.value = pluginContributions.value.filter((entry) => entry.id !== id)
    textarea.value?.focus()
  },
  toggleContribution(item) {
    if (pluginContributions.value.some((entry) => entry.id === item.id)) {
      pluginContributions.value = pluginContributions.value.filter((entry) => entry.id !== item.id)
    } else {
      pluginContributions.value.push(item)
    }
    textarea.value?.focus()
  },
  hasContribution(id) {
    return pluginContributions.value.some((entry) => entry.id === id)
  },
}))

let tokenStart = -1
let dismissedAt = -1

watch(matches, () => {
  active.value = 0
})

watch(
  () => props.disabled,
  (disabled) => {
    if (disabled) close()
  }
)

function close() {
  menuOpen.value = false
  tokenStart = -1
  query.value = ''
}

function onOpenChange(details: { open: boolean }) {
  if (!details.open) close()
}

function autoGrow() {
  const element = textarea.value
  if (!element) return
  element.style.height = 'auto'
  element.style.height = `${Math.min(element.scrollHeight, 112)}px`
}

function openMenu() {
  const element = textarea.value
  if (!element) return
  dismissedAt = -1

  if (!menuOpen.value) {
    invalidate()
    void ensure()
  }

  menuOpen.value = true
  active.value = 0
  if (tokenStart < 0) tokenStart = element.selectionStart ?? draft.value.length
}

function syncMention() {
  const element = textarea.value
  if (!element) return

  const caret = element.selectionStart ?? 0
  const before = draft.value.slice(0, caret)
  const at = before.lastIndexOf('@')

  if (at < 0 || at === dismissedAt) return close()

  const head = at === 0 ? '' : before[at - 1]
  if (head && !/\s/.test(head)) return close()

  const token = before.slice(at + 1)
  if (/\s/.test(token)) return close()

  query.value = token
  openMenu()
  tokenStart = at
}

function apply(file: MentionFile) {
  if (!references.value.some((item) => item.path === file.path)) references.value.push(file)

  const element = textarea.value
  const caret = element?.selectionStart ?? draft.value.length
  const start = tokenStart >= 0 ? tokenStart : caret
  const tail = draft.value.slice(caret)
  draft.value = draft.value.slice(0, start) + (tail.startsWith(' ') ? tail.slice(1) : tail)

  close()
  void nextTick(() => {
    element?.focus()
    element?.setSelectionRange(start, start)
    autoGrow()
  })
}

function removeReference(path: string) {
  references.value = references.value.filter((file) => file.path !== path)
  textarea.value?.focus()
}

function removeContribution(id: string) {
  pluginContributions.value = pluginContributions.value.filter((item) => item.id !== id)
  textarea.value?.focus()
}

function removeAttachment(index: number) {
  attachments.value = attachments.value.filter((_, current) => current !== index)
}

function imageFiles(data: DataTransfer | null): File[] {
  if (!data) return []

  return [...data.items]
    .filter((item) => item.kind === 'file' && item.type.startsWith('image/'))
    .map((item) => item.getAsFile())
    .filter((file): file is File => file !== null)
}

async function addImages(images: File[]) {
  const room = MAX_ATTACHMENTS - attachments.value.length
  if (room <= 0) {
    toaster.create({ type: 'warning', title: t('agent.chat.attachment.limit', { count: MAX_ATTACHMENTS }) })
    return
  }

  if (images.length > room) {
    toaster.create({ type: 'warning', title: t('agent.chat.attachment.limit', { count: MAX_ATTACHMENTS }) })
  }

  for (const image of images.slice(0, room)) {
    try {
      // eslint-disable-next-line no-await-in-loop
      attachments.value.push(await fileToAttachment(image))
    } catch {
      toaster.create({ type: 'error', title: t('agent.chat.attachment.failed'), description: image.name })
    }
  }
}

function onPaste(event: ClipboardEvent) {
  if (props.disabled) return

  const images = imageFiles(event.clipboardData)
  if (images.length === 0) return

  event.preventDefault()
  void addImages(images)
}

function onDragOver(event: DragEvent) {
  if (!event.dataTransfer?.types.includes('Files')) return
  event.preventDefault()
}

function onDrop(event: DragEvent) {
  if (props.disabled) return

  const images = imageFiles(event.dataTransfer)
  if (images.length === 0) return

  event.preventDefault()
  void addImages(images)
}

function insertMention() {
  const element = textarea.value
  if (props.disabled || !element) return

  const start = element.selectionStart ?? draft.value.length
  const end = element.selectionEnd ?? start
  const head = draft.value.slice(0, start)
  const lead = head.length === 0 || /\s$/.test(head) ? '' : ' '
  const inserted = `${lead}@`

  draft.value = `${head}${inserted}${draft.value.slice(end)}`

  void nextTick(() => {
    const caret = head.length + inserted.length
    element.focus()
    element.setSelectionRange(caret, caret)
    autoGrow()
    syncMention()
    tokenStart = caret - 1
  })
}

function submit() {
  const text = draft.value.trim()
  if (props.disabled) return
  if (!text && attachments.value.length === 0 && pluginContributions.value.length === 0) return

  emit('submit', {
    text,
    mode: mode.value,
    references: references.value.map((file) => file.path),
    pluginContributions:
      pluginContributions.value.length > 0 ? [...pluginContributions.value] : undefined,
    attachments: attachments.value,
  })
  draft.value = ''
  references.value = []
  pluginContributions.value = []
  attachments.value = []
  close()
  void nextTick(autoGrow)
}

function onKeydown(event: KeyboardEvent) {
  if (event.isComposing) return

  if (menuOpen.value) {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      active.value = (active.value + 1) % Math.max(matches.value.length, 1)
      return
    }
    if (event.key === 'ArrowUp') {
      event.preventDefault()
      active.value = (active.value - 1 + Math.max(matches.value.length, 1)) % Math.max(matches.value.length, 1)
      return
    }
    if (event.key === 'Enter' || event.key === 'Tab') {
      const file = matches.value[active.value]
      if (file) {
        event.preventDefault()
        apply(file)
      }
      return
    }
    if (event.key === 'Escape') {
      event.preventDefault()
      dismissedAt = tokenStart
      close()
      return
    }
  }

  if (event.key === 'Enter' && !event.shiftKey) {
    event.preventDefault()
    submit()
  }
}

function fill(text: string) {
  draft.value = text
  void nextTick(() => {
    textarea.value?.focus()
    const caret = draft.value.length
    textarea.value?.setSelectionRange(caret, caret)
    autoGrow()
  })
}

defineExpose({ fill })

onMounted(autoGrow)
</script>

<template>
  <form class="shrink-0 px-2.5 pb-2.5 pt-1" @submit.prevent="submit">
    <ArkPopover.Root
      :open="menuOpen"
      :auto-focus="false"
      :initial-focus-el="() => false"
      :close-on-escape="false"
      :close-on-interact-outside="false"
      :positioning="positioning"
      @open-change="onOpenChange"
    >
      <ArkPopover.Anchor as-child>
        <div
          class="rounded-2xl border border-border bg-card shadow-xs transition-[border-color,box-shadow] focus-within:border-ring/50 focus-within:shadow-md focus-within:ring-2 focus-within:ring-ring/15"
          @paste="onPaste"
          @dragover="onDragOver"
          @drop="onDrop"
        >
          <div v-if="attachments.length > 0" class="flex flex-wrap gap-1.5 px-2 pt-2">
            <AttachmentPreview
              v-for="(attachment, index) in attachments"
              :key="`${attachment.name}-${index}`"
              :attachment="attachment"
              removable
              @remove="removeAttachment(index)"
            />
          </div>

          <div
            v-if="references.length > 0 || pluginContributions.length > 0"
            class="flex flex-wrap gap-1 px-2 pt-2"
          >
            <span
              v-for="item in pluginContributions"
              :key="item.id"
              class="inline-flex max-w-[52%] items-center gap-1 rounded-md border border-primary/35 bg-primary/10 py-0.5 pe-0.5 ps-1.5 text-[11px] text-primary"
            >
              <Blocks class="size-3 shrink-0" />
              <span class="truncate" :title="item.tooltip ?? item.label">{{ item.label }}</span>
              <button
                type="button"
                class="ms-0.5 flex size-3.5 shrink-0 cursor-pointer items-center justify-center rounded-sm opacity-70 transition-colors hover:bg-primary/20 hover:opacity-100"
                title="移除扩展引用"
                @click="removeContribution(item.id)"
              >
                <X class="size-2.5" />
              </button>
            </span>
            <span
              v-for="file in references"
              :key="file.path"
              class="inline-flex max-w-[46%] items-center gap-1 rounded-md border border-border/80 bg-background/60 py-0.5 pe-0.5 ps-1.5 text-[11px] text-foreground/80"
            >
              <FileText class="size-3 shrink-0 text-muted-foreground" />
              <span class="truncate" :title="file.path">{{ file.name }}</span>
              <button
                type="button"
                class="ms-0.5 flex size-3.5 shrink-0 cursor-pointer items-center justify-center rounded-sm text-muted-foreground opacity-60 transition-colors hover:bg-accent hover:text-accent-foreground hover:opacity-100"
                :title="t('agent.chat.mention.remove')"
                @click="removeReference(file.path)"
              >
                <X class="size-2.5" />
              </button>
            </span>
          </div>

          <textarea
            ref="textarea"
            v-model="draft"
            rows="1"
            :placeholder="
              props.placeholder ??
              (mode === 'plan'
                ? '描述需求，AI 将先只读探查项目并生成可审批计划...'
                : mode === 'interview'
                  ? '输入面试主题（如：前端综合面试 / React 与浏览器原理），或直接开始...'
                  : t('agent.chat.placeholder'))
            "
            class="block max-h-28 w-full resize-none bg-transparent px-3 pt-2 pb-1 text-[13px] leading-relaxed text-foreground outline-none placeholder:text-muted-foreground/60"
            @input="autoGrow(); syncMention()"
            @keydown="onKeydown"
            @click="syncMention"
            @blur="close"
          />

          <div class="flex items-center gap-1 px-1.5 pb-1.5">
            <!-- Agent / Plan 执行模式胶囊切换 -->
            <div class="me-0.5 flex items-center rounded-lg border border-border/80 bg-muted/45 p-0.5">
              <button
                type="button"
                :disabled="props.disabled"
                class="inline-flex h-5 cursor-pointer items-center gap-1 rounded-md px-1.5 text-[10.5px] font-medium transition-colors disabled:opacity-45"
                :class="
                  mode === 'agent'
                    ? 'bg-card text-primary shadow-2xs'
                    : 'text-muted-foreground hover:text-foreground'
                "
                title="Agent 模式：直接读写与执行工具"
                @click="mode = 'agent'"
              >
                <Sparkles class="size-2.5" />
                <span>Agent</span>
              </button>
              <button
                type="button"
                :disabled="props.disabled"
                class="inline-flex h-5 cursor-pointer items-center gap-1 rounded-md px-1.5 text-[10.5px] font-medium transition-colors disabled:opacity-45"
                :class="
                  mode === 'plan'
                    ? 'bg-card text-primary shadow-2xs'
                    : 'text-muted-foreground hover:text-foreground'
                "
                title="Plan 模式：先只读探查生成计划，人工确认或补充自定义要求后再执行"
                @click="mode = 'plan'"
              >
                <ListChecks class="size-2.5" />
                <span>Plan</span>
              </button>
              <button
                type="button"
                :disabled="props.disabled"
                class="inline-flex h-5 cursor-pointer items-center gap-1 rounded-md px-1.5 text-[10.5px] font-medium transition-colors disabled:opacity-45"
                :class="
                  mode === 'study'
                    ? 'bg-card text-primary shadow-2xs'
                    : 'text-muted-foreground hover:text-foreground'
                "
                title="Study 模式：脚手架式苏格拉底教学，先建知识依赖图并确认学习路线，再逐单元视觉化讲解与主动回忆检验"
                @click="mode = 'study'"
              >
                <GraduationCap class="size-2.5" />
                <span>Study</span>
              </button>
              <button
                type="button"
                :disabled="props.disabled"
                class="inline-flex h-5 cursor-pointer items-center gap-1 rounded-md px-1.5 text-[10.5px] font-medium transition-colors disabled:opacity-45"
                :class="
                  mode === 'interview'
                    ? 'bg-card text-primary shadow-2xs'
                    : 'text-muted-foreground hover:text-foreground'
                "
                title="Interview 模式：从知识库抽题，支持创建 TypeScript 手写题并在工作区实时编写与评审"
                @click="mode = 'interview'"
              >
                <ClipboardCheck class="size-2.5" />
                <span>Interview</span>
              </button>
            </div>

            <button
              type="button"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40"
              :title="t('agent.chat.mention.trigger')"
              :disabled="props.disabled"
              @click="insertMention"
            >
              <AtSign class="size-3.5" />
            </button>

            <!-- 可扩展插件工具栏插槽（安装并启用 openpencil-plugin 等插件后自动挂载扩展按钮） -->
            <PluginSlot
              slot="composer:toolbar"
              app-id="remote-agent"
              :context="composerToolbarContext"
            />

            <span class="hidden truncate text-[10.5px] text-muted-foreground/60 sm:inline">
              {{ t('agent.chat.hint') }}
            </span>

            <div class="ms-auto flex items-center gap-1.5">
              <span v-if="draft.length > 0" class="text-[10.5px] tabular-nums text-muted-foreground/50">{{
                draft.length
              }}</span>
              <button
                v-if="props.disabled"
                type="button"
                title="停止"
                class="flex size-7 cursor-pointer items-center justify-center rounded-lg bg-destructive text-destructive-foreground shadow-xs transition-colors hover:bg-destructive/90"
                @click="emit('stop')"
              >
                <Square class="size-3 fill-current" />
              </button>
              <button
                v-else
                type="submit"
                :disabled="!canSend"
                :title="t('agent.chat.send')"
                class="flex size-7 cursor-pointer items-center justify-center rounded-lg bg-primary text-primary-foreground shadow-xs transition-colors hover:bg-primary/90 disabled:pointer-events-none disabled:bg-muted disabled:text-muted-foreground/40 disabled:shadow-none"
              >
                <SendHorizontal class="size-3.5" />
              </button>
            </div>
          </div>
        </div>
      </ArkPopover.Anchor>

      <ArkPopover.Positioner class="z-50">
        <ArkPopover.Content class="w-full outline-none">
          <MentionMenu
            :files="matches"
            :active="active"
            :query="query"
            :loading="loading"
            @pick="apply"
            @hover="active = $event"
          />
        </ArkPopover.Content>
      </ArkPopover.Positioner>
    </ArkPopover.Root>
  </form>
</template>
