<script setup lang="ts">
import { ref } from 'vue'
import { FolderPlus } from 'lucide-vue-next'
import { detectRuntime } from '@agent/platform'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { bindMafRuntime } from '../services/mafRuntime'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import '../bootstrap'

bindMafRuntime()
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
    class="inline-flex h-7 w-7 shrink-0 cursor-pointer items-center justify-center gap-1.5 rounded-lg border border-border/80 bg-background px-0 text-xs font-medium text-foreground/90 shadow-2xs transition-colors hover:bg-accent hover:text-accent-foreground disabled:opacity-50 lg:w-auto lg:px-2.5"
    title="新建 Agent 项目"
    aria-label="新建 Agent 项目"
    @click="void handleNewProject()"
  >
    <FolderPlus class="size-3.5 shrink-0 text-primary" />
    <span class="hidden lg:inline">新建 Agent 项目</span>
  </button>
</template>
