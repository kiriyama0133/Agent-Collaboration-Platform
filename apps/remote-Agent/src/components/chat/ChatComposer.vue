<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import type { ChatAttachmentDto, MafAgentMode } from '@kiriyama-agent/remote-sdk'
import { ArkPopover, toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { AtSign, Check, FileText, ListChecks, PenTool, SendHorizontal, Sparkles, Square, X } from 'lucide-vue-next'
import { matchMentions, useFileMentions, type MentionFile } from '../../composables/useFileMentions'
import { fileToAttachment, MAX_ATTACHMENTS } from '../../services/images'
import type { AgentPrompt } from '../../services/agentTurn'
import {
  listReferenceableCanvases,
  type CanvasMentionItem,
  type CanvasReference,
} from '../../services/canvasMentions'
import AttachmentPreview from './AttachmentPreview.vue'
import MentionMenu from './MentionMenu.vue'

const props = withDefaults(defineProps<{ disabled?: boolean; placeholder?: string }>(), { disabled: false })
const mode = defineModel<MafAgentMode>('mode', { default: 'agent' })
const emit = defineEmits<{ submit: [prompt: AgentPrompt]; stop: [] }>()

const { t } = useI18n()
const { files, loading, ensure, invalidate } = useFileMentions()

const draft = ref('')
const references = ref<MentionFile[]>([])
const canvasReferences = ref<CanvasReference[]>([])
const attachments = ref<ChatAttachmentDto[]>([])
const textarea = ref<HTMLTextAreaElement>()

const menuOpen = ref(false)
const canvasMenuOpen = ref(false)
const availableCanvases = ref<CanvasMentionItem[]>([])
const loadingCanvases = ref(false)
const query = ref('')
const active = ref(0)

/** 弹层贴着输入卡片上沿展开，宽度与卡片一致，用户不用在「输入」和「列表」之间来回找 */
const positioning = { placement: 'top-start' as const, gutter: 6, sameWidth: true }

const matches = computed(() => matchMentions(files.value, query.value))
const canSend = computed(
  () =>
    !props.disabled &&
    (draft.value.trim().length > 0 ||
      attachments.value.length > 0 ||
      canvasReferences.value.length > 0)
)

/** 本次补全要替换的 `@` 位置；-1 表示没有正在编辑的 token */
let tokenStart = -1
/** 被 Esc 关掉的那个 `@`：光标没离开它之前不重开，否则 Esc 等于没按 */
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
  // 打开只由输入/按钮驱动；这里只接住弹层自己想关的情况
  if (!details.open) close()
}

function autoGrow() {
  const element = textarea.value
  if (!element) return
  element.style.height = 'auto'
  element.style.height = `${Math.min(element.scrollHeight, 112)}px`
}

/**
 * 每次开菜单都重扫一遍文件树：新建和 agent 落盘都不通知这里，
 * 靠缓存会出现「补全里有、点开打不开」。同一次输入过程中不重复扫。
 */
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

/** 从光标往回找一个 `@`：前面必须是行首或空白，`a@b.com` 这种邮箱不能触发 */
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
  // 顺手吃掉 `@` 后面那个空格，别在正文里留下 "…  后面" 这种双空格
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

async function onCanvasMenuOpenChange(details: { open: boolean }) {
  canvasMenuOpen.value = details.open
  if (!details.open) return
  loadingCanvases.value = true
  try {
    availableCanvases.value = await listReferenceableCanvases()
  } finally {
    loadingCanvases.value = false
  }
}

function toggleCanvasReference(canvas: CanvasMentionItem) {
  const exists = canvasReferences.value.some((item) => item.id === canvas.id)
  if (exists) {
    canvasReferences.value = canvasReferences.value.filter((item) => item.id !== canvas.id)
  } else {
    canvasReferences.value.push({ id: canvas.id, name: canvas.name })
  }
  canvasMenuOpen.value = false
  textarea.value?.focus()
}

function removeCanvasReference(canvasId: string) {
  canvasReferences.value = canvasReferences.value.filter((item) => item.id !== canvasId)
  textarea.value?.focus()
}

function removeAttachment(index: number) {
  attachments.value = attachments.value.filter((_, current) => current !== index)
}

/** 只收图片：从浏览器拖一段文字或 HTML 进来，input 框自己能处理 */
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
      // 串行：一张截图解码 + 重编码要几十毫秒，并行处理反而卡住输入
      // eslint-disable-next-line no-await-in-loop
      attachments.value.push(await fileToAttachment(image))
    } catch {
      toaster.create({ type: 'error', title: t('agent.chat.attachment.failed'), description: image.name })
    }
  }
}

/** 粘贴图片：浏览器默认会把它当成一段 HTML/文件名塞进 textarea，必须拦下来 */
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

  // 不拦默认行为的话浏览器会直接打开这张图，整个应用被顶掉
  event.preventDefault()
  void addImages(images)
}

/** 工具栏按钮：在光标处插一个 `@` 再把菜单打开，和手打 `@` 走同一条路径 */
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
  // 只发图片或只引用画布是合法的：正文为空时后端会收到一句占位说明
  if (!text && attachments.value.length === 0 && canvasReferences.value.length === 0) return

  emit('submit', {
    text,
    mode: mode.value,
    references: references.value.map((file) => file.path),
    canvasReferences: canvasReferences.value.length > 0 ? [...canvasReferences.value] : undefined,
    attachments: attachments.value,
  })
  draft.value = ''
  references.value = []
  canvasReferences.value = []
  attachments.value = []
  close()
  void nextTick(autoGrow)
}

function onKeydown(event: KeyboardEvent) {
  // 中文输入法正在选词时，Enter / 方向键都属于输入法，不能抢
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

/** 把一段文字填进输入框（空状态里的示例提示用），直接可发送 */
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

          <div v-if="references.length > 0 || canvasReferences.length > 0" class="flex flex-wrap gap-1 px-2 pt-2">
            <span
              v-for="canvas in canvasReferences"
              :key="canvas.id"
              class="inline-flex max-w-[52%] items-center gap-1 rounded-md border border-primary/35 bg-primary/10 py-0.5 pe-0.5 ps-1.5 text-[11px] text-primary"
            >
              <PenTool class="size-3 shrink-0" />
              <span class="truncate" :title="`OpenPencil 画布：${canvas.name} (${canvas.id})`">{{
                canvas.name
              }}</span>
              <button
                type="button"
                class="ms-0.5 flex size-3.5 shrink-0 cursor-pointer items-center justify-center rounded-sm opacity-70 transition-colors hover:bg-primary/20 hover:opacity-100"
                title="移除画布引用"
                @click="removeCanvasReference(canvas.id)"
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
            <ArkPopover.Root
              :open="canvasMenuOpen"
              :positioning="{ placement: 'top-start', gutter: 6 }"
              @open-change="onCanvasMenuOpenChange"
            >
              <ArkPopover.Trigger as-child>
                <button
                  type="button"
                  class="flex size-6 cursor-pointer items-center justify-center rounded-md transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40"
                  :class="canvasReferences.length > 0 ? 'text-primary' : 'text-muted-foreground'"
                  title="引用 OpenPencil 画布"
                  :disabled="props.disabled"
                >
                  <PenTool class="size-3.5" />
                </button>
              </ArkPopover.Trigger>
              <ArkPopover.Positioner class="z-50">
                <ArkPopover.Content
                  class="w-64 rounded-xl border border-border bg-popover p-1.5 text-popover-foreground shadow-lg outline-none"
                >
                  <div class="mb-1 flex items-center justify-between px-2 py-1 text-[11px] font-medium text-muted-foreground">
                    <span>引用 OpenPencil 画布</span>
                    <span class="text-[10px] opacity-75">{{ availableCanvases.length }}</span>
                  </div>
                  <div v-if="loadingCanvases" class="px-2 py-3 text-center text-[11px] text-muted-foreground">
                    正在读取画布列表…
                  </div>
                  <div
                    v-else-if="availableCanvases.length === 0"
                    class="px-2 py-3 text-center text-[11px] text-muted-foreground"
                  >
                    暂无可用画布，请先在 OpenPencil 中创建
                  </div>
                  <div v-else class="max-h-52 space-y-0.5 overflow-y-auto">
                    <button
                      v-for="canvas in availableCanvases"
                      :key="canvas.id"
                      type="button"
                      class="flex w-full cursor-pointer items-center gap-2 rounded-lg px-2 py-1.5 text-left text-xs transition-colors hover:bg-accent hover:text-accent-foreground"
                      @click="toggleCanvasReference(canvas)"
                    >
                      <PenTool class="size-3.5 shrink-0 text-primary" />
                      <div class="min-w-0 flex-1">
                        <div class="truncate font-medium text-foreground">{{ canvas.name }}</div>
                        <div class="truncate text-[10px] text-muted-foreground">
                          {{ canvas.active ? '当前激活画布' : canvas.id }}
                          <template v-if="canvas.nodeCount !== undefined"> · {{ canvas.nodeCount }} 图层</template>
                        </div>
                      </div>
                      <Check
                        v-if="canvasReferences.some((item) => item.id === canvas.id)"
                        class="size-3.5 shrink-0 text-primary"
                      />
                    </button>
                  </div>
                </ArkPopover.Content>
              </ArkPopover.Positioner>
            </ArkPopover.Root>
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
