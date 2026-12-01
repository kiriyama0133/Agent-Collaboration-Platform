<script setup lang="ts">
import { Plus } from 'lucide-vue-next'
import { useI18n } from '@agent/locales'
import { useChatSession } from '../composables/useChatSession'
import ConversationItem from './ConversationItem.vue'

const { t } = useI18n()
const {
  conversations,
  activeConversationId,
  openConversation,
  createConversation,
  renameConversation,
  setPinned,
  deleteConversation,
} = useChatSession()

function onAction({ id, action }: { id: string; action: string }) {
  if (action === 'delete') {
    void deleteConversation(id)
    return
  }

  if (action === 'pin') {
    const item = conversations.value.find((entry) => entry.id === id)
    if (item) void setPinned(id, !item.isPinned)
  }
}
</script>

<template>
  <div class="flex h-full flex-col gap-1">
    <button
      type="button"
      class="flex w-full cursor-pointer items-center gap-2 rounded-lg px-3 py-2 text-sm font-medium text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
      @click="createConversation()"
    >
      <Plus class="size-4 shrink-0" />
      <span class="truncate">{{ t('chat.newConversation') }}</span>
    </button>

    <p
      v-if="conversations.length === 0"
      class="px-2 py-6 text-center text-xs leading-relaxed text-muted-foreground"
    >
      {{ t('chat.noConversations') }}
    </p>

    <ul v-else class="flex-1 space-y-0.5 overflow-y-auto">
      <li v-for="conversation in conversations" :key="conversation.id">
        <ConversationItem
          :conversation="conversation"
          :active="conversation.id === activeConversationId"
          @select="openConversation"
          @action="onAction"
          @rename="({ id, title }) => renameConversation(id, title)"
        />
      </li>
    </ul>
  </div>
</template>
