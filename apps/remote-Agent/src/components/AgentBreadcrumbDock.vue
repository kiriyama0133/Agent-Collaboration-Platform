<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { storeToRefs } from 'pinia'
import { ChevronRight, FolderOpen } from 'lucide-vue-next'
import { toaster } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { useAgentWorkspace } from '../composables/useAgentWorkspace'
import { useAgentProjectStore } from '../stores/agentProjectStore'
import '../bootstrap'

const { t } = useI18n()
const projectStore = useAgentProjectStore()
const { current: currentProject } = storeToRefs(projectStore)
const { activePath, revealDirectory, revealAndOpenFile } = useAgentWorkspace()

onMounted(() => {
  void projectStore.initialize()
})

interface CrumbSegment {
  label: string
  targetPath: string
  isFile: boolean
}

const pathSegments = computed<CrumbSegment[]>(() => {
  const raw = activePath.value
  if (!raw) return []
  const parts = raw.split('/').filter(Boolean)
  return parts.map((part, idx) => ({
    label: part,
    targetPath: `/${parts.slice(0, idx + 1).join('/')}`,
    isFile: idx === parts.length - 1,
  }))
})

const cwdDisplay = computed(() => currentProject.value?.path || currentProject.value?.name || '')

async function handleCopyCwd() {
  const text = cwdDisplay.value
  if (!text) return
  try {
    await navigator.clipboard.writeText(text)
    toaster.success({
      title: t('agent.topBar.cwdCopied'),
      description: text,
    })
  } catch {
    // 忽略无剪贴板权限环境
  }
}

function handleSegmentClick(seg: CrumbSegment) {
  if (seg.isFile) {
    void revealAndOpenFile(seg.targetPath)
  } else {
    revealDirectory(seg.targetPath)
  }
}
</script>

<template>
  <nav
    aria-label="Workspace breadcrumb"
    class="flex min-w-0 items-center gap-1 text-xs text-muted-foreground"
  >
    <span class="shrink-0 text-border select-none">/</span>

    <button
      v-if="currentProject"
      type="button"
      class="inline-flex max-w-[180px] cursor-pointer items-center gap-1 rounded px-1.5 py-0.5 font-mono text-xs text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
      :title="currentProject.path ? `CWD: ${currentProject.path}` : currentProject.name"
      @click="void handleCopyCwd()"
    >
      <FolderOpen class="size-3 shrink-0 opacity-75" />
      <span class="truncate">{{ currentProject.name }}</span>
    </button>
    <span v-else class="truncate px-1 text-xs text-muted-foreground/70">
      {{ t('agent.topBar.noProject') }}
    </span>

    <template v-for="seg in pathSegments" :key="seg.targetPath">
      <ChevronRight class="size-3 shrink-0 text-muted-foreground/50" />
      <button
        type="button"
        class="max-w-[140px] cursor-pointer truncate rounded px-1 py-0.5 font-mono text-[11px] transition-colors hover:bg-accent hover:text-foreground"
        :class="seg.isFile ? 'font-medium text-foreground/85' : 'text-muted-foreground'"
        :title="seg.targetPath"
        @click="handleSegmentClick(seg)"
      >
        {{ seg.label }}
      </button>
    </template>
  </nav>
</template>
