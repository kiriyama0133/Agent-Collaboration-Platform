<script setup lang="ts">
import { computed } from 'vue'
import { ListChecks, MoreHorizontal, PencilLine, Pin, Share2, Trash2 } from 'lucide-vue-next'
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
}>()

const { t } = useI18n()

const actions = computed<DropdownItem[]>(() => [
  { value: 'rename', label: t('chat.actions.rename'), icon: PencilLine },
  { value: 'pin', label: t('chat.actions.pin'), icon: Pin },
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

function onAction(value: string) {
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
    <button
      type="button"
      class="min-w-0 flex-1 cursor-pointer overflow-hidden px-3 py-2 text-left text-sm text-ellipsis whitespace-nowrap"
      @click="emit('select', props.conversation.id)"
    >
      {{ props.conversation.title || t('chat.newConversation') }}
    </button>

    <Dropdown :items="actions" @select="onAction">
      <template #trigger>
        <button
          type="button"
          class="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground/70 opacity-0 transition-all duration-150 group-hover:opacity-100 hover:bg-background hover:text-foreground focus-visible:opacity-100 active:scale-90 data-[state=open]:bg-background data-[state=open]:opacity-100"
          :aria-label="t('chat.actions.more')"
        >
          <MoreHorizontal class="size-4" />
        </button>
      </template>
    </Dropdown>
  </div>
</template>
