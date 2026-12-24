<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { Button, NumberInput, toaster } from '@agent/design-system'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { Loader2, Plus, RotateCcw, Save, Scissors, X } from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import {
  DEFAULT_SEPARATORS,
  escapeSeparator,
  unescapeSeparator,
  useRagOllama,
  type ChunkTokenizer,
  type ChunkingConfig,
} from '../services/ragOllama'

const { t } = useRagI18n()
const host = useRemoteHost()
const { chunkingConfig, savingChunking, loadAll, saveChunkingConfig } = useRagOllama(host?.ipc.maf)

const form = reactive<ChunkingConfig>({
  chunkSize: chunkingConfig.value.chunkSize,
  chunkOverlap: chunkingConfig.value.chunkOverlap,
  separators: [...chunkingConfig.value.separators],
  tokenizer: chunkingConfig.value.tokenizer,
})

const newSeparatorInput = ref('')

const tokenizerOptions = computed<Array<{ id: ChunkTokenizer; label: string; description: string }>>(() => [
  { id: 'cl100k_base', label: t('chunking.tokCl100kLabel'), description: t('chunking.tokCl100kDesc') },
  { id: 'o200k_base', label: t('chunking.tokO200kLabel'), description: t('chunking.tokO200kDesc') },
  { id: 'heuristic', label: t('chunking.tokHeuristicLabel'), description: t('chunking.tokHeuristicDesc') },
  { id: 'char', label: t('chunking.tokCharLabel'), description: t('chunking.tokCharDesc') },
])

function syncFromStore(source: ChunkingConfig) {
  form.chunkSize = source.chunkSize
  form.chunkOverlap = source.chunkOverlap
  form.separators = [...source.separators]
  form.tokenizer = source.tokenizer
}

watch(
  chunkingConfig,
  (next) => {
    syncFromStore(next)
  },
  { immediate: true }
)

onMounted(() => {
  void loadAll()
})

function handleChunkSizeChange(val: number) {
  form.chunkSize = val
  if (form.chunkOverlap >= val) {
    form.chunkOverlap = Math.max(0, Math.floor(val / 4))
  }
}

function addSeparator() {
  const raw = newSeparatorInput.value
  if (!raw) return
  const decoded = unescapeSeparator(raw)
  if (!form.separators.includes(decoded)) {
    form.separators.push(decoded)
  }
  newSeparatorInput.value = ''
}

function removeSeparator(index: number) {
  if (form.separators.length <= 1) return
  form.separators.splice(index, 1)
}

function resetSeparators() {
  form.separators = [...DEFAULT_SEPARATORS]
}

async function handleSave() {
  const saved = await saveChunkingConfig({
    chunkSize: form.chunkSize,
    chunkOverlap: Math.min(form.chunkOverlap, Math.max(0, form.chunkSize - 1)),
    separators: [...form.separators],
    tokenizer: form.tokenizer,
  })
  if (!saved) return
  toaster.create({
    type: 'success',
    title: t('chunking.toastSaved'),
    description: `${saved.chunkSize} / ${saved.chunkOverlap} · ${saved.tokenizer}`,
  })
}

const inputClass =
  'h-8 w-full rounded-lg border border-border bg-background px-2.5 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus:border-primary/60'
</script>

<template>
  <div class="space-y-5">
    <div class="rounded-xl border border-border bg-muted/25 px-4 py-3">
      <div class="flex items-center gap-2 text-sm font-medium text-foreground">
        <Scissors class="size-4 text-primary" />
        <span>{{ t('chunking.title') }}</span>
      </div>
      <p class="mt-0.5 text-xs text-muted-foreground">{{ t('chunking.desc') }}</p>
    </div>

    <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
      <label class="space-y-1">
        <span class="block text-xs font-medium text-foreground">{{ t('chunking.chunkSize') }}</span>
        <NumberInput
          :model-value="form.chunkSize"
          :min="64"
          :max="8192"
          :step="64"
          class="w-full"
          @commit="handleChunkSizeChange"
        />
        <span class="block text-[11px] text-muted-foreground">{{ t('chunking.chunkSizeHint') }}</span>
      </label>

      <label class="space-y-1">
        <span class="block text-xs font-medium text-foreground">{{ t('chunking.chunkOverlap') }}</span>
        <NumberInput
          :model-value="form.chunkOverlap"
          :min="0"
          :max="Math.max(0, form.chunkSize - 1)"
          :step="16"
          class="w-full"
          @commit="(val) => (form.chunkOverlap = val)"
        />
        <span class="block text-[11px] text-muted-foreground">{{ t('chunking.chunkOverlapHint') }}</span>
      </label>
    </div>

    <div class="space-y-2">
      <span class="block text-xs font-medium text-foreground">{{ t('chunking.tokenizer') }}</span>
      <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <button
          v-for="opt in tokenizerOptions"
          :key="opt.id"
          type="button"
          class="flex cursor-pointer flex-col items-start rounded-xl border px-3 py-2.5 text-left transition-colors"
          :class="
            form.tokenizer === opt.id
              ? 'border-primary bg-primary/8 text-foreground'
              : 'border-border bg-background text-muted-foreground hover:border-primary/40 hover:text-foreground'
          "
          @click="form.tokenizer = opt.id"
        >
          <span class="font-mono text-xs font-medium text-foreground">{{ opt.label }}</span>
          <span class="mt-0.5 text-[11px] text-muted-foreground">{{ opt.description }}</span>
        </button>
      </div>
    </div>

    <div class="space-y-2.5 rounded-xl border border-border bg-background p-3.5">
      <div class="flex items-center justify-between gap-2">
        <div>
          <div class="text-xs font-medium text-foreground">{{ t('chunking.separators') }}</div>
          <p class="text-[11px] text-muted-foreground">{{ t('chunking.separatorsHint') }}</p>
        </div>
        <Button variant="ghost" size="sm" class="h-7 px-2 text-[11px]" @click="resetSeparators">
          <RotateCcw class="size-3" />
          <span>{{ t('chunking.resetDefaults') }}</span>
        </Button>
      </div>

      <div class="flex flex-wrap items-center gap-1.5">
        <span
          v-for="(sep, index) in form.separators"
          :key="`${index}-${sep}`"
          class="inline-flex items-center gap-1 rounded-md border border-border bg-muted/40 px-2 py-1 font-mono text-[11px] text-foreground"
        >
          <span class="text-[10px] text-muted-foreground">{{ index + 1 }}.</span>
          <span>{{ escapeSeparator(sep) }}</span>
          <button
            v-if="form.separators.length > 1"
            type="button"
            class="ml-0.5 cursor-pointer rounded text-muted-foreground hover:text-destructive"
            @click="removeSeparator(index)"
          >
            <X class="size-3" />
          </button>
        </span>
      </div>

      <div class="flex items-center gap-2">
        <input
          v-model="newSeparatorInput"
          type="text"
          :placeholder="t('chunking.addSeparatorPlaceholder')"
          :class="inputClass"
          @keydown.enter.prevent="addSeparator"
        />
        <Button
          variant="outline"
          size="sm"
          class="shrink-0"
          :disabled="!newSeparatorInput"
          @click="addSeparator"
        >
          <Plus class="size-3.5" />
          <span>{{ t('chunking.add') }}</span>
        </Button>
      </div>
    </div>

    <div class="flex items-center justify-end pt-1">
      <Button size="sm" :disabled="savingChunking" @click="handleSave">
        <Loader2 v-if="savingChunking" class="size-3.5 animate-spin" />
        <Save v-else class="size-3.5" />
        <span>{{ t('chunking.save') }}</span>
      </Button>
    </div>
  </div>
</template>
