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
    <span class="hidden shrink-0 text-border select-none md:inline">/</span>

    <button
      v-if="currentProject"
      type="button"
      class="inline-flex h-7 w-7 shrink-0 cursor-pointer items-center justify-center gap-1 rounded-lg px-0 font-mono text-xs text-muted-foreground transition-colors hover:bg-accent hover:text-foreground md:h-auto md:w-auto md:max-w-[180px] md:rounded md:px-1.5 md:py-0.5"
      :title="currentProject.path ? `CWD: ${currentProject.path}` : currentProject.name"
      :aria-label="currentProject.name"
      @click="void handleCopyCwd()"
    >
      <FolderOpen class="size-3.5 shrink-0 opacity-75 md:size-3" />
      <span class="hidden truncate md:inline">{{ currentProject.name }}</span>
    </button>
    <span v-else class="hidden truncate px-1 text-xs text-muted-foreground/70 md:inline">
      {{ t('agent.topBar.noProject') }}
    </span>

    <template v-for="seg in pathSegments" :key="seg.targetPath">
      <ChevronRight class="hidden size-3 shrink-0 text-muted-foreground/50 lg:inline" />
      <button
        type="button"
        class="hidden max-w-[140px] cursor-pointer truncate rounded px-1 py-0.5 font-mono text-[11px] transition-colors hover:bg-accent hover:text-foreground lg:inline-block"
        :class="seg.isFile ? 'font-medium text-foreground/85' : 'text-muted-foreground'"
        :title="seg.targetPath"
        @click="handleSegmentClick(seg)"
      >
        {{ seg.label }}
      </button>
    </template>
  </nav>
</template>
