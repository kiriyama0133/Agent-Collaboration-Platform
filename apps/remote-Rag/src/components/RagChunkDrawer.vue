<script setup lang="ts">
import { ref, watch } from 'vue'
import { Badge, Button, Drawer, Switch, toaster } from '@agent/design-system'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { Loader2, RefreshCw } from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import {
  useRagDocuments,
  type RagChunkDto,
  type RagDocumentDto,
} from '../services/ragDocuments'

const { t } = useRagI18n()

const props = defineProps<{
  open: boolean
  document: RagDocumentDto | null
}>()

const emit = defineEmits<{
  'update:open': [value: boolean]
}>()

const host = useRemoteHost()
const { listChunks, setChunkEnabled, reindexDocuments } = useRagDocuments(host?.ipc.maf)

const chunks = ref<RagChunkDto[]>([])
const loading = ref(false)
const reindexing = ref(false)

async function loadChunks(docId: string) {
  loading.value = true
  try {
    chunks.value = await listChunks(docId)
  } finally {
    loading.value = false
  }
}

watch(
  () => [props.open, props.document?.id] as const,
  ([isOpen, docId]) => {
    if (isOpen && docId) {
      void loadChunks(docId)
    }
  },
  { immediate: true }
)

async function handleToggleChunk(chunk: RagChunkDto, next: boolean) {
  chunk.enabled = next
  try {
    await setChunkEnabled(chunk.id, next)
  } catch (err) {
    chunk.enabled = !next
    toaster.create({
      type: 'error',
      title: t('drawer.toastToggleFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

async function handleReindex() {
  if (!props.document || reindexing.value) return
  reindexing.value = true
  try {
    await reindexDocuments([props.document.id])
    toaster.create({
      type: 'info',
      title: t('drawer.toastReindexQueued'),
      description: props.document.name,
    })
    emit('update:open', false)
  } finally {
    reindexing.value = false
  }
}
</script>

<template>
  <Drawer
    :open="open"
    side="right"
    size="lg"
    :title="document?.name || t('drawer.defaultTitle')"
    @update:open="(v: boolean) => emit('update:open', v)"
  >
    <div class="flex h-full flex-col">
      <div
        v-if="document"
        class="flex flex-wrap items-center gap-2 border-b border-border bg-muted/25 px-5 py-2.5 font-mono text-[11px] text-muted-foreground"
      >
        <span>{{ t('drawer.chunkCount', { count: chunks.length || document.chunkCount }) }}</span>
        <span>·</span>
        <span>{{ document.format }}</span>
        <template v-if="document.embeddingModel">
          <span>·</span>
          <span class="text-primary">{{ document.embeddingModel }}</span>
        </template>
      </div>

      <div class="flex-1 space-y-3 overflow-y-auto p-5">
        <div
          v-if="loading"
          class="flex items-center justify-center gap-2 py-12 text-xs text-muted-foreground"
        >
          <Loader2 class="size-4 animate-spin" />
          <span>{{ t('drawer.loading') }}</span>
        </div>

        <div
          v-else-if="chunks.length === 0"
          class="rounded-xl border border-dashed border-border py-12 text-center text-xs text-muted-foreground"
        >
          {{ t('drawer.empty') }}
        </div>

        <div
          v-for="chunk in chunks"
          :key="chunk.id"
          class="space-y-2 rounded-xl border border-border bg-card p-3.5 transition-opacity"
          :class="chunk.enabled ? '' : 'opacity-55'"
        >
          <div class="flex items-center justify-between gap-2">
            <div class="flex min-w-0 items-center gap-2">
              <span class="font-mono text-[11px] font-medium text-primary">
                #{{ String(chunk.chunkIndex + 1).padStart(2, '0') }} ·
                {{ t('drawer.tokens', { count: chunk.tokenCount }) }}
              </span>
              <Badge v-if="chunk.headingPath" variant="secondary" class="max-w-56 truncate text-[10px]">
                {{ chunk.headingPath }}
              </Badge>
            </div>
            <Switch
              :model-value="chunk.enabled"
              @update:model-value="(val) => handleToggleChunk(chunk, val)"
            />
          </div>
          <p class="whitespace-pre-wrap break-words text-xs leading-relaxed text-foreground/90">
            {{ chunk.content }}
          </p>
        </div>
      </div>

      <div class="flex items-center justify-between border-t border-border bg-muted/20 px-5 py-3">
        <Button variant="outline" size="sm" :disabled="reindexing || !document" @click="handleReindex">
          <RefreshCw class="size-3.5" :class="reindexing ? 'animate-spin' : ''" />
          <span>{{ t('drawer.reindex') }}</span>
        </Button>
        <Button size="sm" @click="emit('update:open', false)">{{ t('drawer.done') }}</Button>
      </div>
    </div>
  </Drawer>
</template>
