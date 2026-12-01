<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { ArkPopover } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { AtSign, FileText, SendHorizontal, X } from 'lucide-vue-next'
import { matchMentions, useFileMentions, type MentionFile } from '../../composables/useFileMentions'
import type { AgentPrompt } from '../../services/agentTurn'
import MentionMenu from './MentionMenu.vue'

const props = withDefaults(defineProps<{ disabled?: boolean; placeholder?: string }>(), { disabled: false })
const emit = defineEmits<{ submit: [prompt: AgentPrompt] }>()

const { t } = useI18n()
const { files, loading, ensure, invalidate } = useFileMentions()

const draft = ref('')
const references = ref<MentionFile[]>([])
const textarea = ref<HTMLTextAreaElement>()

const menuOpen = ref(false)
const query = ref('')
const active = ref(0)

/** 弹层贴着输入卡片上沿展开，宽度与卡片一致，用户不用在「输入」和「列表」之间来回找 */
const positioning = { placement: 'top-start' as const, gutter: 6, sameWidth: true }

const matches = computed(() => matchMentions(files.value, query.value))
const canSend = computed(() => !props.disabled && draft.value.trim().length > 0)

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
  if (!text || props.disabled) return

  emit('submit', { text, references: references.value.map((file) => file.path) })
  draft.value = ''
  references.value = []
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
  <form class="px-2.5 pb-2.5 pt-1" @submit.prevent="submit">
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
        >
          <div v-if="references.length > 0" class="flex flex-wrap gap-1 px-2 pt-2">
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
            :placeholder="props.placeholder ?? t('agent.chat.placeholder')"
            class="block max-h-28 w-full resize-none bg-transparent px-3 pt-2 pb-1 text-[13px] leading-relaxed text-foreground outline-none placeholder:text-muted-foreground/60"
            @input="autoGrow(); syncMention()"
            @keydown="onKeydown"
            @click="syncMention"
            @blur="close"
          />

          <div class="flex items-center gap-1 px-1.5 pb-1.5">
            <button
              type="button"
              class="flex size-6 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground disabled:pointer-events-none disabled:opacity-40"
              :title="t('agent.chat.mention.trigger')"
              :disabled="props.disabled"
              @click="insertMention"
            >
              <AtSign class="size-3.5" />
            </button>
            <span class="hidden truncate text-[10.5px] text-muted-foreground/60 sm:inline">
              {{ t('agent.chat.hint') }}
            </span>

            <div class="ms-auto flex items-center gap-1.5">
              <span v-if="draft.length > 0" class="text-[10.5px] tabular-nums text-muted-foreground/50">{{
                draft.length
              }}</span>
              <button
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
