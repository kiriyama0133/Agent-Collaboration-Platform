<script setup lang="ts">
import { ref, watch } from 'vue'
import { Button, Switch, toaster } from '@agent/design-system'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { FileText, FolderOpen, Loader2, Upload, X } from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import { useRagDocuments } from '../services/ragDocuments'

export type ImportModalTab = 'file' | 'folder' | 'text'

const { t } = useRagI18n()

const props = defineProps<{
  open: boolean
  initialTab?: ImportModalTab
}>()

const emit = defineEmits<{
  'update:open': [value: boolean]
}>()

const host = useRemoteHost()
const { importFiles, importFolder, importText } = useRagDocuments(host?.ipc.maf)

const activeTab = ref<ImportModalTab>('file')
const selectedFiles = ref<string[]>([])
const folderPath = ref('')
const watchFolder = ref(true)
const textTitle = ref('')
const textContent = ref('')
const strategy = ref('markdown_heading')
const submitting = ref(false)

watch(
  () => props.open,
  (isOpen) => {
    if (isOpen) {
      activeTab.value = props.initialTab ?? 'file'
    }
  }
)

function close() {
  if (submitting.value) return
  emit('update:open', false)
}

async function pickLocalFile() {
  if (!host?.ipc.pickPath) return
  try {
    const picked = await host.ipc.pickPath({
      kind: 'file',
      title: t('importModal.pickFileDialogTitle'),
      filters: [{ name: t('importModal.pickFileFilterName'), extensions: ['md', 'markdown', 'txt'] }],
    })
    if (picked && !selectedFiles.value.includes(picked)) {
      selectedFiles.value.push(picked)
    }
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('importModal.errPickFile'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

async function pickLocalFolder() {
  if (!host?.ipc.pickPath) return
  try {
    const picked = await host.ipc.pickPath({
      kind: 'directory',
      title: t('importModal.pickFolderDialogTitle'),
    })
    if (picked) folderPath.value = picked
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('importModal.errPickFolder'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

function removePickedFile(index: number) {
  selectedFiles.value.splice(index, 1)
}

async function handleSubmit() {
  if (submitting.value) return
  submitting.value = true
  try {
    if (activeTab.value === 'file') {
      if (selectedFiles.value.length === 0) {
        toaster.create({ type: 'warning', title: t('importModal.warnNoFile') })
        return
      }
      const res = await importFiles([...selectedFiles.value], strategy.value)
      selectedFiles.value = []
      toaster.create({
        type: 'success',
        title: t('importModal.toastFilesQueued'),
        description: t('importModal.toastFilesSummary', {
          added: res.added,
          updated: res.updated,
          skipped: res.skipped,
        }),
      })
      emit('update:open', false)
    } else if (activeTab.value === 'folder') {
      if (!folderPath.value.trim()) {
        toaster.create({ type: 'warning', title: t('importModal.warnNoFolder') })
        return
      }
      const res = await importFolder(folderPath.value.trim(), watchFolder.value, strategy.value)
      toaster.create({
        type: 'success',
        title: t('importModal.toastFolderDone'),
        description: t('importModal.toastFolderSummary', {
          added: res.added,
          updated: res.updated,
          skipped: res.skipped,
        }),
      })
      emit('update:open', false)
    } else {
      if (!textContent.value.trim()) {
        toaster.create({ type: 'warning', title: t('importModal.warnNoText') })
        return
      }
      await importText(textTitle.value.trim(), textContent.value, t('importModal.tabText'), strategy.value)
      textTitle.value = ''
      textContent.value = ''
      toaster.create({
        type: 'success',
        title: t('importModal.toastTextQueued'),
      })
      emit('update:open', false)
    }
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('importModal.toastImportFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  } finally {
    submitting.value = false
  }
}

const inputClass =
  'h-9 w-full rounded-lg border border-border bg-background px-3 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus:border-primary/60'
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      class="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4 backdrop-blur-[1px]"
      @click.self="close"
    >
      <div
        role="dialog"
        aria-modal="true"
        class="w-full max-w-xl overflow-hidden rounded-2xl border border-border bg-card shadow-2xl"
      >
        <div class="flex items-center justify-between border-b border-border px-5 py-3.5">
          <h2 class="text-sm font-semibold text-foreground">{{ t('importModal.title') }}</h2>
          <button
            type="button"
            class="inline-flex size-7 cursor-pointer items-center justify-center rounded-full text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
            @click="close"
          >
            <X class="size-4" />
          </button>
        </div>

        <div class="space-y-4 p-5">
          <div class="inline-flex items-center gap-1 rounded-full border border-border bg-muted/40 p-1">
            <button
              type="button"
              class="cursor-pointer rounded-full px-3.5 py-1 text-xs font-medium transition-colors"
              :class="
                activeTab === 'file'
                  ? 'bg-background text-foreground shadow-2xs'
                  : 'text-muted-foreground hover:text-foreground'
              "
              @click="activeTab = 'file'"
            >
              {{ t('importModal.tabFile') }}
            </button>
            <button
              type="button"
              class="cursor-pointer rounded-full px-3.5 py-1 text-xs font-medium transition-colors"
              :class="
                activeTab === 'folder'
                  ? 'bg-background text-foreground shadow-2xs'
                  : 'text-muted-foreground hover:text-foreground'
              "
              @click="activeTab = 'folder'"
            >
              {{ t('importModal.tabFolder') }}
            </button>
            <button
              type="button"
              class="cursor-pointer rounded-full px-3.5 py-1 text-xs font-medium transition-colors"
              :class="
                activeTab === 'text'
                  ? 'bg-background text-foreground shadow-2xs'
                  : 'text-muted-foreground hover:text-foreground'
              "
              @click="activeTab = 'text'"
            >
              {{ t('importModal.tabText') }}
            </button>
          </div>

          <div v-if="activeTab === 'file'" class="space-y-3">
            <button
              type="button"
              class="flex w-full cursor-pointer flex-col items-center justify-center gap-1.5 rounded-xl border border-dashed border-border bg-muted/20 px-4 py-6 text-center transition-colors hover:border-primary/50 hover:bg-muted/35"
              @click="pickLocalFile"
            >
              <Upload class="size-6 text-primary" />
              <span class="text-xs font-medium text-foreground">{{ t('importModal.pickFileTitle') }}</span>
              <span class="text-[11px] text-muted-foreground">{{ t('importModal.pickFileDesc') }}</span>
            </button>

            <div v-if="selectedFiles.length > 0" class="max-h-32 space-y-1 overflow-y-auto">
              <div
                v-for="(file, idx) in selectedFiles"
                :key="file"
                class="flex items-center justify-between gap-2 rounded-lg border border-border bg-background px-2.5 py-1.5 text-xs"
              >
                <div class="flex min-w-0 items-center gap-2">
                  <FileText class="size-3.5 shrink-0 text-primary" />
                  <span class="truncate font-mono text-[11px] text-foreground">{{ file }}</span>
                </div>
                <button
                  type="button"
                  class="cursor-pointer text-muted-foreground hover:text-destructive"
                  @click="removePickedFile(idx)"
                >
                  <X class="size-3.5" />
                </button>
              </div>
            </div>
          </div>

          <div v-else-if="activeTab === 'folder'" class="space-y-3">
            <label class="block space-y-1.5">
              <span class="block text-xs font-medium text-foreground">{{ t('importModal.folderPathLabel') }}</span>
              <div class="flex items-center gap-2">
                <input
                  v-model="folderPath"
                  type="text"
                  :placeholder="t('importModal.folderPathPlaceholder')"
                  :class="`${inputClass} font-mono`"
                />
                <Button variant="outline" size="sm" class="shrink-0" @click="pickLocalFolder">
                  <FolderOpen class="size-3.5" />
                  <span>{{ t('importModal.browse') }}</span>
                </Button>
              </div>
            </label>

            <div class="flex items-center justify-between rounded-xl border border-border bg-muted/20 px-3.5 py-2.5">
              <div>
                <div class="text-xs font-medium text-foreground">{{ t('importModal.incrementalSyncTitle') }}</div>
                <p class="text-[11px] text-muted-foreground">
                  {{ t('importModal.incrementalSyncDesc') }}
                </p>
              </div>
              <Switch v-model="watchFolder" />
            </div>
          </div>

          <div v-else class="space-y-3">
            <label class="block space-y-1.5">
              <span class="block text-xs font-medium text-foreground">{{ t('importModal.textTitleLabel') }}</span>
              <input
                v-model="textTitle"
                type="text"
                :placeholder="t('importModal.textTitlePlaceholder')"
                :class="inputClass"
              />
            </label>
            <label class="block space-y-1.5">
              <span class="block text-xs font-medium text-foreground">{{ t('importModal.textContentLabel') }}</span>
              <textarea
                v-model="textContent"
                rows="4"
                :placeholder="t('importModal.textContentPlaceholder')"
                class="w-full rounded-lg border border-border bg-background p-3 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus:border-primary/60"
              />
            </label>
          </div>

          <div class="border-t border-border/70 pt-3">
            <label class="block space-y-1.5">
              <span class="block text-xs font-medium text-muted-foreground">{{ t('importModal.strategyLabel') }}</span>
              <select v-model="strategy" :class="inputClass">
                <option value="markdown_heading">{{ t('importModal.strategyMarkdown') }}</option>
                <option value="standard">{{ t('importModal.strategyStandard') }}</option>
                <option value="long">{{ t('importModal.strategyLong') }}</option>
              </select>
            </label>
          </div>
        </div>

        <div class="flex items-center justify-end gap-2 border-t border-border bg-muted/20 px-5 py-3">
          <Button variant="outline" size="sm" :disabled="submitting" @click="close">
            {{ t('importModal.cancel') }}
          </Button>
          <Button size="sm" :disabled="submitting" @click="handleSubmit">
            <Loader2 v-if="submitting" class="size-3.5 animate-spin" />
            <span>{{ t('importModal.confirm') }}</span>
          </Button>
        </div>
      </div>
    </div>
  </Teleport>
</template>
