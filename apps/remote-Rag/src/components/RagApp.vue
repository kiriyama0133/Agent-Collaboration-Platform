<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { Badge, Button, SearchInput, toaster } from '@agent/design-system'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { CheckCircle2, CloudUpload, FileText, FolderOpen, Loader2, X } from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import {
  useRagDocuments,
  type DocumentFilterStatus,
  type RagDocumentDto,
} from '../services/ragDocuments'
import { formatBytes } from '../services/ragOllama'
import RagChunkDrawer from './RagChunkDrawer.vue'
import RagDocumentTable from './RagDocumentTable.vue'
import RagImportModal, { type ImportModalTab } from './RagImportModal.vue'

const { t } = useRagI18n()
const host = useRemoteHost()
const {
  documents,
  total,
  page,
  pageSize,
  stats,
  queueStatus,
  loadInitial,
  setFilter,
  setPage,
  setPageSize,
  subscribePolling,
  importFiles,
  reindexDocuments,
  setDocumentEnabled,
  setDocumentsEnabled,
  setDocumentPinned,
  deleteDocuments,
} = useRagDocuments(host?.ipc.maf)

const searchQuery = ref('')
const searchWrapRef = ref<HTMLElement | null>(null)
const statusFilter = ref<DocumentFilterStatus>('all')
const selectedIds = reactive(new Set<string>())
const lastAnchorIndex = ref<number | null>(null)
const draggingOver = ref(false)

const importModalOpen = ref(false)
const importModalTab = ref<ImportModalTab>('file')

const drawerOpen = ref(false)
const activeDrawerDoc = ref<RagDocumentDto | null>(null)

let stopPolling: (() => void) | null = null

function handleGlobalKeydown(event: KeyboardEvent) {
  if (host && !host.isActive.value) return
  if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
    event.preventDefault()
    searchWrapRef.value?.querySelector('input')?.focus()
    return
  }
  if (event.key === 'Escape' && selectedIds.size > 0) {
    selectedIds.clear()
    lastAnchorIndex.value = null
  }
}

onMounted(() => {
  void loadInitial()
  stopPolling = subscribePolling()
  window.addEventListener('keydown', handleGlobalKeydown)
})

onBeforeUnmount(() => {
  stopPolling?.()
  stopPolling = null
  window.removeEventListener('keydown', handleGlobalKeydown)
})

watch([statusFilter, searchQuery], ([nextStatus, nextQuery]) => {
  selectedIds.clear()
  lastAnchorIndex.value = null
  void setFilter(nextStatus, nextQuery)
})

const selectedDocsOnPage = computed(() =>
  documents.value.filter((d) => selectedIds.has(d.id))
)

const allSelectedEnabled = computed(
  () => selectedDocsOnPage.value.length > 0 && selectedDocsOnPage.value.every((d) => d.enabled)
)

function openImport(tab: ImportModalTab = 'file') {
  importModalTab.value = tab
  importModalOpen.value = true
}

function handleRowClick(doc: RagDocumentDto, index: number, event: MouseEvent) {
  const isRange = event.shiftKey && lastAnchorIndex.value !== null
  const isToggle = event.ctrlKey || event.metaKey

  if (isRange) {
    const start = Math.min(lastAnchorIndex.value!, index)
    const end = Math.max(lastAnchorIndex.value!, index)
    if (!isToggle) selectedIds.clear()
    for (let i = start; i <= end; i++) {
      const target = documents.value[i]
      if (target) selectedIds.add(target.id)
    }
    return
  }

  if (isToggle) {
    if (selectedIds.has(doc.id)) selectedIds.delete(doc.id)
    else selectedIds.add(doc.id)
    lastAnchorIndex.value = index
    return
  }

  if (selectedIds.size === 1 && selectedIds.has(doc.id)) {
    selectedIds.clear()
    lastAnchorIndex.value = null
  } else {
    selectedIds.clear()
    selectedIds.add(doc.id)
    lastAnchorIndex.value = index
  }
}

async function handleToggleEnabled(doc: RagDocumentDto, enabled: boolean) {
  try {
    await setDocumentEnabled(doc.id, enabled)
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('app.toastToggleFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

async function handleTogglePin(doc: RagDocumentDto, pinned: boolean) {
  try {
    await setDocumentPinned(doc.id, pinned)
    toaster.create({
      type: 'success',
      title: pinned ? t('app.toastPinned') : t('app.toastUnpinned'),
      description: doc.name,
    })
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('app.toastPinFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

function handleInspect(doc: RagDocumentDto) {
  activeDrawerDoc.value = doc
  drawerOpen.value = true
}

async function handleRetry(doc: RagDocumentDto) {
  await reindexDocuments([doc.id])
  toaster.create({
    type: 'info',
    title: t('app.toastReindexQueued'),
    description: doc.name,
  })
}

async function handleDelete(doc: RagDocumentDto) {
  await deleteDocuments([doc.id])
  selectedIds.delete(doc.id)
  toaster.create({
    type: 'success',
    title: t('app.toastDeleted'),
    description: doc.name,
  })
}

async function handleBulkToggleEnabled(enabled: boolean) {
  const ids = selectedDocsOnPage.value.map((d) => d.id)
  if (ids.length === 0) return
  try {
    await setDocumentsEnabled(ids, enabled)
    toaster.create({
      type: 'success',
      title: enabled
        ? t('app.toastBulkEnabled', { count: ids.length })
        : t('app.toastBulkDisabled', { count: ids.length }),
    })
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('app.toastBulkToggleFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

async function handleBulkDelete() {
  const ids = selectedDocsOnPage.value.map((d) => d.id)
  if (ids.length === 0) return
  await deleteDocuments(ids)
  selectedIds.clear()
  lastAnchorIndex.value = null
  toaster.create({
    type: 'success',
    title: t('app.toastBulkDeleted', { count: ids.length }),
  })
}

async function handlePageChange(nextPage: number) {
  selectedIds.clear()
  lastAnchorIndex.value = null
  await setPage(nextPage)
}

async function handlePageSizeChange(nextSize: number) {
  selectedIds.clear()
  lastAnchorIndex.value = null
  await setPageSize(nextSize)
}

async function handleDrop(event: DragEvent) {
  draggingOver.value = false
  const files = event.dataTransfer?.files
  if (!files || files.length === 0) return

  const paths: string[] = []
  const bridge = (window as { agentBridge?: { remoteApps?: { getPathForFile?: (f: File) => string } } })
    .agentBridge
  for (let i = 0; i < files.length; i++) {
    const file = files.item(i)
    if (!file) continue
    const resolved =
      bridge?.remoteApps?.getPathForFile?.(file) ||
      (file as File & { path?: string }).path ||
      ''
    if (resolved) paths.push(resolved)
  }

  if (paths.length === 0) {
    toaster.create({
      type: 'warning',
      title: t('app.toastDropNoPath'),
      description: t('app.toastDropNoPathDesc'),
    })
    return
  }

  try {
    const res = await importFiles(paths, 'markdown_heading')
    toaster.create({
      type: 'success',
      title: t('app.toastDropSuccess'),
      description: t('app.toastDropSummary', {
        added: res.added,
        updated: res.updated,
        skipped: res.skipped,
      }),
    })
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('app.toastDropFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

const filterTabs = computed<Array<{ id: DocumentFilterStatus; label: string }>>(() => [
  { id: 'all', label: t('app.filterAll') },
  { id: 'ready', label: t('app.filterReady') },
  { id: 'indexing', label: t('app.filterIndexing') },
  { id: 'error', label: t('app.filterError') },
])
</script>

<template>
  <div class="flex h-full w-full flex-col overflow-hidden bg-background text-foreground">
    <main class="mx-auto flex min-h-0 w-full max-w-7xl flex-1 flex-col gap-4 px-6 pt-5 pb-5">
      <!-- Overview + Stats Strip -->
      <section class="flex shrink-0 flex-col justify-between gap-4 lg:flex-row lg:items-center">
        <div class="flex items-center gap-2.5">
          <h1 class="text-lg font-semibold tracking-tight text-foreground">{{ t('app.title') }}</h1>
          <Badge variant="secondary" class="rounded-full font-mono text-[11px] tabular-nums">
            {{ t('app.docCount', { count: total }) }}
          </Badge>
        </div>

        <div class="grid grid-cols-3 gap-4 rounded-xl border border-border bg-card px-5 py-2.5">
          <div class="flex flex-col">
            <span class="text-[11px] text-muted-foreground">{{ t('app.statsChunks') }}</span>
            <span class="font-mono text-base font-semibold tabular-nums text-foreground">
              {{ stats.totalChunks.toLocaleString() }}
            </span>
          </div>
          <div class="flex flex-col border-l border-border/70 pl-4">
            <span class="text-[11px] text-muted-foreground">{{ t('app.statsSources') }}</span>
            <span class="font-mono text-base font-semibold tabular-nums text-foreground">
              {{ t('app.statsSourcesValue', { count: stats.sourceCount }) }}
            </span>
          </div>
          <div class="flex flex-col border-l border-border/70 pl-4">
            <span class="text-[11px] text-muted-foreground">{{ t('app.statsSize') }}</span>
            <span class="font-mono text-base font-semibold tabular-nums text-foreground">
              {{ formatBytes(stats.totalBytes) }}
            </span>
          </div>
        </div>
      </section>

      <!-- Dropzone + Indexing Queue -->
      <section class="grid shrink-0 grid-cols-1 items-stretch gap-4 lg:grid-cols-12">
        <div
          class="flex cursor-pointer flex-col justify-between gap-3 rounded-xl border border-dashed bg-card px-5 py-3.5 transition-colors sm:flex-row sm:items-center lg:col-span-7"
          :class="
            draggingOver
              ? 'border-primary bg-primary/5'
              : 'border-border hover:border-primary/50'
          "
          @click="openImport('file')"
          @dragover.prevent="draggingOver = true"
          @dragleave.prevent="draggingOver = false"
          @drop.prevent="handleDrop"
        >
          <div class="flex items-center gap-3.5">
            <div class="flex size-10 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary">
              <CloudUpload class="size-5" />
            </div>
            <div class="min-w-0">
              <div class="text-sm font-medium text-foreground">{{ t('app.dropTitle') }}</div>
              <p class="text-xs text-muted-foreground">
                {{ t('app.dropDesc') }}
              </p>
            </div>
          </div>

          <div class="flex shrink-0 items-center gap-2" @click.stop>
            <Button variant="outline" size="sm" class="rounded-full" @click="openImport('folder')">
              <FolderOpen class="size-3.5" />
              <span>{{ t('app.linkFolder') }}</span>
            </Button>
            <Button variant="outline" size="sm" class="rounded-full" @click="openImport('text')">
              <FileText class="size-3.5" />
              <span>{{ t('app.plainText') }}</span>
            </Button>
          </div>
        </div>

        <!-- Non-blocking Indexing Queue Card -->
        <div class="flex flex-col justify-between gap-2 rounded-xl border border-border bg-card px-5 py-3.5 lg:col-span-5">
          <div class="flex items-center justify-between gap-2">
            <div class="flex items-center gap-2">
              <Loader2
                v-if="queueStatus.running"
                class="size-4 animate-spin text-amber-500"
              />
              <CheckCircle2 v-else class="size-4 text-emerald-500" />
              <span class="text-sm font-medium text-foreground">{{ t('app.queueTitle') }}</span>
              <span
                v-if="queueStatus.running || queueStatus.pendingCount > 0"
                class="rounded-full bg-amber-500/12 px-2 py-0.5 text-[10.5px] font-medium tabular-nums text-amber-600 dark:text-amber-400"
              >
                {{ t('app.queueRunning', { count: queueStatus.pendingCount + (queueStatus.running ? 1 : 0) }) }}
              </span>
              <span
                v-else
                class="rounded-full bg-emerald-500/12 px-2 py-0.5 text-[10.5px] font-medium text-emerald-600 dark:text-emerald-400"
              >
                {{ t('app.queueIdle') }}
              </span>
            </div>
            <span v-if="queueStatus.running" class="font-mono text-xs tabular-nums text-muted-foreground">
              {{ queueStatus.percent }}%
            </span>
          </div>

          <div class="space-y-1.5">
            <div class="truncate text-xs text-muted-foreground">
              <template v-if="queueStatus.running && queueStatus.currentDocumentName">
                <span class="font-medium text-foreground">{{ queueStatus.currentDocumentName }}</span>
                · {{ queueStatus.stage }}
              </template>
              <template v-else-if="queueStatus.lastError">
                <span class="text-destructive">
                  {{ t('app.queueLastError', { error: queueStatus.lastError }) }}
                </span>
              </template>
              <template v-else>
                {{ t('app.queueAllDone') }}
              </template>
            </div>
            <div class="h-1.5 w-full overflow-hidden rounded-full bg-muted">
              <div
                class="h-full rounded-full bg-primary transition-all duration-300"
                :style="{ width: `${queueStatus.running ? Math.max(queueStatus.percent, 6) : 0}%` }"
              />
            </div>
          </div>
        </div>
      </section>

      <!-- Toolbar + Full-height Paginated Document Table -->
      <section class="flex min-h-0 flex-1 flex-col gap-3">
        <div class="flex shrink-0 flex-col justify-between gap-3 md:flex-row md:items-center">
          <div class="flex flex-wrap items-center gap-2.5">
            <div ref="searchWrapRef">
              <SearchInput
                v-model="searchQuery"
                :placeholder="t('app.searchPlaceholder')"
                class="w-64"
              />
            </div>

            <div class="inline-flex items-center gap-0.5 rounded-full border border-border bg-muted/40 p-1">
              <button
                v-for="tab in filterTabs"
                :key="tab.id"
                type="button"
                class="cursor-pointer rounded-full px-3 py-1 text-xs font-medium transition-colors"
                :class="
                  statusFilter === tab.id
                    ? 'bg-background text-foreground shadow-2xs'
                    : 'text-muted-foreground hover:text-foreground'
                "
                @click="statusFilter = tab.id"
              >
                {{ tab.label }}
              </button>
            </div>
          </div>

          <!-- Shift / Ctrl multi-select bulk bar -->
          <div
            v-if="selectedDocsOnPage.length > 0"
            class="flex items-center gap-2 rounded-full border border-primary/25 bg-primary/8 px-3 py-1 text-xs"
          >
            <span class="font-medium tabular-nums text-primary">
              {{ t('app.selectedCount', { count: selectedDocsOnPage.length }) }}
            </span>
            <button
              type="button"
              class="cursor-pointer rounded-full bg-primary px-2.5 py-0.5 text-[11px] font-medium text-primary-foreground transition-colors hover:bg-primary/90"
              @click="handleBulkToggleEnabled(!allSelectedEnabled)"
            >
              {{ allSelectedEnabled ? t('app.bulkDisable') : t('app.bulkEnable') }}
            </button>
            <button
              type="button"
              class="cursor-pointer rounded-full bg-destructive/15 px-2.5 py-0.5 text-[11px] font-medium text-destructive transition-colors hover:bg-destructive hover:text-destructive-foreground"
              @click="handleBulkDelete"
            >
              {{ t('app.bulkDelete') }}
            </button>
            <button
              type="button"
              :aria-label="t('app.clearSelection')"
              class="inline-flex size-5 cursor-pointer items-center justify-center rounded-full text-muted-foreground hover:bg-muted hover:text-foreground"
              @click="selectedIds.clear()"
            >
              <X class="size-3" />
            </button>
          </div>
        </div>

        <RagDocumentTable
          :documents="documents"
          :selected-ids="selectedIds"
          :total="total"
          :page="page"
          :page-size="pageSize"
          @row-click="handleRowClick"
          @toggle-enabled="handleToggleEnabled"
          @toggle-pin="handleTogglePin"
          @inspect="handleInspect"
          @retry="handleRetry"
          @delete="handleDelete"
          @page-change="handlePageChange"
          @page-size-change="handlePageSizeChange"
        />
      </section>
    </main>

    <RagImportModal v-model:open="importModalOpen" :initial-tab="importModalTab" />
    <RagChunkDrawer v-model:open="drawerOpen" :document="activeDrawerDoc" />
  </div>
</template>
