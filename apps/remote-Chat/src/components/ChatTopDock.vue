<script setup lang="ts">
import { MessageSquarePlus } from 'lucide-vue-next'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { useChatSession } from '../composables/useChatSession'

const host = useRemoteHost()
const { createConversation } = useChatSession()

async function handleNewChat() {
  if (host) {
    await host.navigate('remote-chat')
  }
  createConversation()
}
</script>

<template>
  <button
    type="button"
    class="inline-flex h-7 w-7 shrink-0 cursor-pointer items-center justify-center gap-1.5 rounded-lg border border-border/80 bg-background px-0 text-xs font-medium text-foreground/90 shadow-2xs transition-colors hover:bg-accent hover:text-accent-foreground lg:w-auto lg:px-2.5"
    title="新建聊天会话"
    aria-label="新建聊天会话"
    @click="void handleNewChat()"
  >
    <MessageSquarePlus class="size-3.5 shrink-0 text-primary" />
    <span class="hidden lg:inline">新聊天</span>
  </button>
</template>
