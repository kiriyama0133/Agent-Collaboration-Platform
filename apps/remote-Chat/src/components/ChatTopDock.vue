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
    class="inline-flex h-5 cursor-pointer items-center gap-1 rounded px-2 text-[11px] font-medium text-foreground/85 transition-colors hover:bg-accent hover:text-accent-foreground"
    title="新建聊天会话"
    @click="void handleNewChat()"
  >
    <MessageSquarePlus class="size-3 shrink-0" />
    <span>新聊天</span>
  </button>
</template>
