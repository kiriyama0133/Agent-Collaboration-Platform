<script setup lang="ts">
import { ref } from 'vue'
import { FolderPlus } from 'lucide-vue-next'
import { detectRuntime } from '@agent/platform'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import '../bootstrap'

const host = useRemoteHost()
const store = useAgentProjectStore()
const isDesktop = detectRuntime().capabilities.storage === 'native'
const creating = ref(false)

async function handleNewProject() {
  if (creating.value) return
  creating.value = true
  try {
    if (host) {
      await host.navigate('remote-agent')
    }
    await store.initialize()
    if (isDesktop) {
      await store.create('')
    } else {
      await store.create(`Project ${store.projects.length + 1}`)
    }
  } catch (error) {
    console.error('Failed to create Agent project from top dock', error)
  } finally {
    creating.value = false
  }
}
</script>

<template>
  <button
    type="button"
    :disabled="creating"
    class="inline-flex h-5 cursor-pointer items-center gap-1 rounded px-2 text-[11px] font-medium text-foreground/85 transition-colors hover:bg-accent hover:text-accent-foreground disabled:opacity-50"
    title="新建 Agent 项目"
    @click="void handleNewProject()"
  >
    <FolderPlus class="size-3 shrink-0" />
    <span>新建 Agent 项目</span>
  </button>
</template>
