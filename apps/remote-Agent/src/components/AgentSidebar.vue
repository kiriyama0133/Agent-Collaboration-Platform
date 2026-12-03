<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue'
import { FolderClosed, Plus, X } from 'lucide-vue-next'
import { Skeleton } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { detectRuntime } from '@agent/platform'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import '../bootstrap'

/**
 * 宿主「共享容器」里属于 Agent 的那一格：列出 agent 项目。
 * 来源是项目清单（web 为 projects.json，desktop 为 sqlite）——工作区里新建的文件夹不是项目，项目也不是文件夹。
 */
const { t } = useI18n()
const store = useAgentProjectStore()
/** 桌面端的项目是磁盘上的真实目录，所以"新建"变成选文件夹——判据是存储能力，不是平台名 */
const isDesktop = detectRuntime().capabilities.storage === 'native'

const creating = ref(false)
const draft = ref('')
const draftInput = ref<HTMLInputElement>()

onMounted(() => {
  void store.initialize()
})

function startCreate() {
  // 桌面端的"新建"就是选文件夹：没有内联输入框这一步
  if (isDesktop) {
    if (creating.value) return

    creating.value = true
    store
      .create('')
      .catch((error: unknown) => {
        console.error('Failed to open the project folder', error)
      })
      .finally(() => {
        creating.value = false
      })
    return
  }

  creating.value = true
  draft.value = ''
  void nextTick(() => draftInput.value?.focus())
}

function cancelCreate() {
  creating.value = false
  draft.value = ''
}

async function commitCreate() {
  const name = draft.value.trim()
  if (!name) {
    cancelCreate()
    return
  }

  await store.create(name)
  cancelCreate()
}
</script>

<template>
  <div class="flex h-full flex-col">
    <div class="flex h-8 shrink-0 items-center gap-1 px-3">
      <span class="text-[11px] font-medium tracking-wide text-muted-foreground uppercase">
        {{ t('agent.sidebar.title') }}
      </span>
      <button
        type="button"
        class="ms-auto flex h-5 w-5 cursor-pointer items-center justify-center rounded text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
        :title="t('agent.project.create')"
        @click="startCreate"
      >
        <Plus class="size-3.5" />
      </button>
    </div>

    <div v-if="creating" class="flex shrink-0 items-center gap-1 px-1.5 pb-1.5">
      <input
        ref="draftInput"
        v-model="draft"
        :placeholder="t('agent.project.placeholder')"
        class="h-7 min-w-0 flex-1 rounded border border-input bg-background px-2 text-[13px] text-foreground outline-none focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25"
        @keydown.enter.prevent="commitCreate"
        @keydown.esc.prevent="cancelCreate"
      />
      <button
        type="button"
        class="flex h-6 w-6 shrink-0 cursor-pointer items-center justify-center rounded text-muted-foreground hover:bg-accent"
        :title="t('agent.create.cancel')"
        @click="cancelCreate"
      >
        <X class="size-3.5" />
      </button>
    </div>

    <div class="min-h-0 flex-1 overflow-auto px-1.5">
      <div v-if="store.loading && store.projects.length === 0" class="space-y-1.5 px-1.5 py-2">
        <Skeleton v-for="row in 4" :key="row" class="h-7" :class="row % 2 === 0 ? 'w-4/5' : 'w-full'" />
      </div>
      <p v-else-if="store.projects.length === 0" class="px-2 py-3 text-xs text-muted-foreground">
        {{ t('agent.sidebar.empty') }}
      </p>
      <template v-else>
        <button
          v-for="project in store.projects"
          :key="project.id"
          type="button"
          class="flex w-full cursor-pointer items-center gap-2 rounded-lg px-2 py-1.5 text-left text-sm transition-colors"
          :class="
            project.id === store.currentId
              ? 'bg-accent text-accent-foreground'
              : 'text-muted-foreground hover:bg-accent/60 hover:text-accent-foreground'
          "
          :title="project.name"
          @click="store.open(project.id)"
        >
          <FolderClosed class="size-4 shrink-0" />
          <span class="truncate">{{ project.name }}</span>
        </button>
      </template>
    </div>
  </div>
</template>
