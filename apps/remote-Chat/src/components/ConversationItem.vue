<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { Check, ListChecks, MoreHorizontal, PencilLine, Pin, PinOff, Share2, Trash2, X } from 'lucide-vue-next'
import { Dropdown, type DropdownItem } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import type { ConversationSummary } from '../stores/chatStore'

interface Props {
  conversation: ConversationSummary
  active?: boolean
}

const props = withDefaults(defineProps<Props>(), { active: false })

const emit = defineEmits<{
  select: [id: string]
  action: [payload: { id: string; action: string }]
  rename: [payload: { id: string; title: string }]
}>()

const { t } = useI18n()

const editing = ref(false)
const draft = ref('')
const inputRef = ref<HTMLInputElement | null>(null)

const canCommit = computed(() => draft.value.trim().length > 0)

const actions = computed<DropdownItem[]>(() => [
  { value: 'rename', label: t('chat.actions.rename'), icon: PencilLine },
  {
    value: 'pin',
    label: props.conversation.isPinned ? t('chat.actions.unpin') : t('chat.actions.pin'),
    icon: props.conversation.isPinned ? PinOff : Pin,
  },
  { value: 'share', label: t('chat.actions.share'), icon: Share2 },
  {
    value: 'multi-select',
    label: t('chat.actions.multiSelect'),
    icon: ListChecks,
    separatorBefore: true,
  },
  {
    value: 'delete',
    label: t('chat.actions.delete'),
    icon: Trash2,
    danger: true,
    separatorBefore: true,
  },
])

async function startEditing() {
  draft.value = props.conversation.title
  editing.value = true
  await nextTick()
  // 菜单关闭时会把焦点还给触发按钮，晚一个宏任务再抢回输入框
  window.setTimeout(() => inputRef.value?.select(), 0)
}

function cancelEditing() {
  editing.value = false
  draft.value = ''
}

function commitEditing() {
  const title = draft.value.trim()
  editing.value = false
  draft.value = ''

  if (!title || title === props.conversation.title) return
  emit('rename', { id: props.conversation.id, title })
}

function onAction(value: string) {
  if (value === 'rename') {
    void startEditing()
    return
  }

  emit('action', { id: props.conversation.id, action: value })
}
</script>

<template>
  <div
    class="group flex min-w-0 items-center rounded-lg pr-2 transition-colors"
    :class="
      props.active
        ? 'bg-accent text-accent-foreground'
        : 'text-muted-foreground hover:bg-accent/60 hover:text-accent-foreground'
    "
  >
    <div v-if="editing" class="conversation-editor">
      <input
        ref="inputRef"
        v-model="draft"
        class="h-7 min-w-0 flex-1 rounded-md border border-input bg-background px-2 text-[13px] text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
        maxlength="200"
        :aria-label="t('chat.actions.rename')"
        @keydown.enter.prevent="commitEditing"
        @keydown.esc.prevent="cancelEditing"
      />
      <button
        type="button"
        class="conversation-icon-btn text-foreground hover:bg-accent"
        :disabled="!canCommit"
        :aria-label="t('chat.actions.save')"
        @click="commitEditing"
      >
        <Check class="size-3.5" />
      </button>
      <button
        type="button"
        class="conversation-icon-btn hover:bg-accent"
        :aria-label="t('chat.actions.cancel')"
        @click="cancelEditing"
      >
        <X class="size-3.5" />
      </button>
    </div>

    <template v-else>
      <button type="button" class="conversation-title" @click="emit('select', props.conversation.id)">
        {{ props.conversation.title || t('chat.newConversation') }}
      </button>

      <Pin
        v-if="props.conversation.isPinned"
        class="size-3 shrink-0 text-muted-foreground/70"
        :aria-label="t('chat.actions.pin')"
      />

      <Dropdown :items="actions" @select="onAction">
        <template #trigger>
          <button
            type="button"
            class="conversation-actions flex size-7 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground/70 opacity-0 transition-all duration-150 group-hover:opacity-100 hover:bg-background hover:text-foreground focus-visible:opacity-100 active:scale-90 data-[state=open]:bg-background data-[state=open]:opacity-100"
            :aria-label="t('chat.actions.more')"
          >
            <MoreHorizontal class="size-4" />
          </button>
        </template>
      </Dropdown>
    </template>
  </div>
</template>

<style scoped>
/* 内联声明，避免样式只在宿主 Tailwind 扫到远程源码时才生效 */
.conversation-title {
  min-width: 0;
  flex: 1 1 auto;
  padding: 0.5rem 0.75rem;
  border: 0;
  background: transparent;
  color: inherit;
  font: inherit;
  line-height: 1.25rem;
  text-align: left;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  cursor: pointer;
}

/* 让三点不贴右边缘：留出 8px 内缩，配合行内 pr-2 共 16px */
.conversation-actions {
  margin-right: 0.5rem;
}

.conversation-editor {
  display: flex;
  flex: 1 1 auto;
  align-items: center;
  gap: 0.125rem;
  min-width: 0;
  padding: 0.25rem 0 0.25rem 0.375rem;
}

.conversation-icon-btn {
  display: flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: 1.5rem;
  height: 1.5rem;
  border: 0;
  border-radius: 0.375rem;
  background: transparent;
  color: inherit;
  cursor: pointer;
}

.conversation-icon-btn:disabled {
  opacity: 0.4;
  cursor: not-allowed;
}
</style>
