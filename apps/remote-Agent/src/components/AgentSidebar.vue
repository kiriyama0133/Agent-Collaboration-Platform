<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue'
import { Plus, X } from 'lucide-vue-next'
import { ArkDialog, Button, Skeleton, toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { detectRuntime } from '@agent/platform'
import { bindMafRuntime } from '../services/mafRuntime'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import ProjectItem from './ProjectItem.vue'
import '../bootstrap'

/**
 * 宿主「共享容器」里属于 Agent 的那一格：列出 agent 项目。
 * 来源是项目清单（web 为 projects.json，desktop 为 sqlite）——工作区里新建的文件夹不是项目，项目也不是文件夹。
 */
bindMafRuntime()
const { t } = useI18n()
const store = useAgentProjectStore()
/** 桌面端的项目是磁盘上的真实目录，所以"新建"变成选文件夹——判据是存储能力，不是平台名 */
const isDesktop = detectRuntime().capabilities.storage === 'native'

const creating = ref(false)
const draft = ref('')
const draftInput = ref<HTMLInputElement>()
const pendingDelete = ref<{ id: string; name: string } | null>(null)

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

async function handleRename(payload: { id: string; name: string }) {
  try {
    await store.rename(payload.id, payload.name)
    toaster.success({ title: `已重命名为「${payload.name}」` })
  } catch (error) {
    toaster.error({
      title: '重命名项目失败',
      description: error instanceof Error ? error.message : String(error),
    })
  }
}

function handleTogglePin(id: string) {
  const pinned = store.togglePin(id)
  toaster.success({ title: pinned ? '已置顶项目' : '已取消置顶' })
}

async function confirmDelete() {
  if (!pendingDelete.value) return
  const target = pendingDelete.value
  pendingDelete.value = null
  try {
    await store.remove(target.id)
    toaster.success({ title: `已移除项目「${target.name}」` })
  } catch (error) {
    toaster.error({
      title: '移除项目失败',
      description: error instanceof Error ? error.message : String(error),
    })
  }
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

    <div class="min-h-0 flex-1 space-y-0.5 overflow-auto px-1.5">
      <div v-if="store.loading && store.projects.length === 0" class="space-y-1.5 px-1.5 py-2">
        <Skeleton v-for="row in 4" :key="row" class="h-7" :class="row % 2 === 0 ? 'w-4/5' : 'w-full'" />
      </div>
      <p v-else-if="store.projects.length === 0" class="px-2 py-3 text-xs text-muted-foreground">
        {{ t('agent.sidebar.empty') }}
      </p>
      <template v-else>
        <ProjectItem
          v-for="project in store.sortedProjects"
          :key="project.id"
          :project="project"
          :active="project.id === store.currentId"
          :pinned="store.isPinned(project.id)"
          @select="store.open($event)"
          @rename="handleRename"
          @pin="handleTogglePin"
          @delete="pendingDelete = $event"
        />
      </template>
    </div>

    <ArkDialog.Root
      :open="pendingDelete !== null"
      @open-change="
        (details) => {
          if (!details.open) pendingDelete = null
        }
      "
    >
      <Teleport to="body">
        <ArkDialog.Backdrop class="fixed inset-0 z-50 bg-black/40 backdrop-blur-[1px]" />
        <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
          <ArkDialog.Content
            class="w-full max-w-sm rounded-2xl border border-border bg-background p-5 shadow-xl outline-none"
          >
            <ArkDialog.Title class="text-sm font-semibold text-foreground">
              确认移除项目？
            </ArkDialog.Title>
            <ArkDialog.Description class="mt-1.5 text-xs leading-relaxed text-muted-foreground">
              将从项目列表中移除「{{ pendingDelete?.name }}」{{
                isDesktop ? '（不会删除本机磁盘上的原文件夹）。' : '并清理其工作区缓存。'
              }}
            </ArkDialog.Description>
            <div class="mt-4 flex justify-end gap-2">
              <Button variant="outline" size="sm" @click="pendingDelete = null">取消</Button>
              <Button variant="destructive" size="sm" @click="confirmDelete">确认移除</Button>
            </div>
          </ArkDialog.Content>
        </ArkDialog.Positioner>
      </Teleport>
    </ArkDialog.Root>
  </div>
</template>
