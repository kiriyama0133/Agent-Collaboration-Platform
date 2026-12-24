<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { Button, NumberInput, Switch, toaster } from '@agent/design-system'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import {
  AlertCircle,
  Check,
  CheckCircle2,
  Cpu,
  Download,
  Loader2,
  PlugZap,
  RefreshCw,
  Save,
  Sparkles,
  X,
} from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import {
  formatBytes,
  OLLAMA_ICON_URL,
  useRagOllama,
  type OllamaConfig,
  type OllamaConnectionStatus,
  type OllamaModelDto,
} from '../services/ragOllama'

const { t } = useRagI18n()
const host = useRemoteHost()
const {
  ollamaConfig,
  ollamaStatus,
  models,
  pullState,
  savingOllama,
  testingOllama,
  loadingModels,
  available,
  loadAll,
  saveOllamaConfig,
  testOllama,
  listModels,
  showModel,
  startPull,
  cancelPull,
  subscribeStatusPolling,
} = useRagOllama(host?.ipc.maf)

const form = reactive<OllamaConfig>({ ...ollamaConfig.value })
const testResult = ref<OllamaConnectionStatus | null>(null)
const customModelName = ref('')
const iconFailed = ref(false)
const inspectingModel = ref<string | null>(null)
let stopPolling: (() => void) | null = null

const recommendedModels = computed(() => [
  { name: 'bge-m3', dimensions: '1024d', sizeHint: '~1.2 GB', description: t('ollama.recBgeDesc') },
  { name: 'nomic-embed-text', dimensions: '768d', sizeHint: '~274 MB', description: t('ollama.recNomicDesc') },
  { name: 'mxbai-embed-large', dimensions: '1024d', sizeHint: '~670 MB', description: t('ollama.recMxbaiDesc') },
  { name: 'qwen3-embedding', dimensions: t('ollama.recVariableDims'), sizeHint: '~4.7 GB', description: t('ollama.recQwenDesc') },
])

function syncFromStore(source: OllamaConfig) {
  form.enabled = source.enabled
  form.baseUrl = source.baseUrl
  form.heartbeatIntervalSeconds = source.heartbeatIntervalSeconds
  form.embeddingModel = source.embeddingModel
  form.embeddingDimensions = source.embeddingDimensions
}

watch(
  ollamaConfig,
  (next) => {
    syncFromStore(next)
  },
  { immediate: true }
)

onMounted(async () => {
  await loadAll()
  stopPolling = subscribeStatusPolling()
  if (ollamaStatus.value.state === 'connected') {
    void listModels(form.baseUrl)
  }
})

onBeforeUnmount(() => {
  stopPolling?.()
  stopPolling = null
})

const displayStatus = computed(() => testResult.value ?? ollamaStatus.value)

const installedModelNames = computed(() => {
  const set = new Set<string>()
  for (const m of models.value) {
    set.add(m.name)
    if (m.name.endsWith(':latest')) {
      set.add(m.name.slice(0, -7))
    }
  }
  return set
})

function isModelSelected(name: string): boolean {
  if (!form.embeddingModel) return false
  if (form.embeddingModel === name) return true
  return form.embeddingModel.replace(/:latest$/, '') === name.replace(/:latest$/, '')
}

async function handleTest() {
  const res = await testOllama({ ...form })
  testResult.value = res
  if (res.state === 'connected') {
    void listModels(form.baseUrl)
    toaster.create({
      type: 'success',
      title: t('ollama.toastConnected'),
      description: [
        res.version ? `Ollama v${res.version}` : null,
        typeof res.latencyMs === 'number' ? `${res.latencyMs}ms` : null,
      ]
        .filter(Boolean)
        .join(' · '),
    })
  } else {
    toaster.create({
      type: 'error',
      title: t('ollama.toastFailed'),
      description: res.error ?? t('ollama.toastFailedDesc'),
    })
  }
}

async function handleSave() {
  const saved = await saveOllamaConfig({ ...form })
  if (!saved) return
  testResult.value = null
  const modelLabel = form.embeddingModel
    ? `${form.embeddingModel}${form.embeddingDimensions ? ` ${form.embeddingDimensions}d` : ''}`
    : ''
  toaster.create({
    type: 'success',
    title: t('ollama.toastSaved'),
    description: modelLabel
      ? t('ollama.toastSavedModel', { model: modelLabel })
      : t('ollama.toastSavedOk'),
  })
}

async function handleRefreshModels() {
  const list = await listModels(form.baseUrl)
  if (list.length === 0 && displayStatus.value.state !== 'connected') {
    toaster.create({
      type: 'warning',
      title: t('ollama.toastNoModels'),
      description: t('ollama.toastNoModelsDesc'),
    })
  }
}

async function handleSelectModel(model: OllamaModelDto) {
  form.embeddingModel = model.name
  form.embeddingDimensions = model.embeddingDimensions ?? null

  if (!form.embeddingDimensions) {
    inspectingModel.value = model.name
    try {
      const detail = await showModel(model.name, form.baseUrl)
      if (detail?.embeddingDimensions) {
        form.embeddingDimensions = detail.embeddingDimensions
      }
    } finally {
      inspectingModel.value = null
    }
  }
}

async function handlePull(modelName: string) {
  const target = modelName.trim()
  if (!target) return
  try {
    await startPull(target, form.baseUrl)
    toaster.create({
      type: 'info',
      title: t('ollama.toastPullStarted', { model: target }),
      description: t('ollama.toastPullStartedDesc'),
    })
  } catch (err) {
    toaster.create({
      type: 'error',
      title: t('ollama.toastPullFailed'),
      description: err instanceof Error ? err.message : String(err),
    })
  }
}

async function handleCancelPull() {
  await cancelPull()
  toaster.create({
    type: 'info',
    title: t('ollama.toastPullCancelled'),
  })
}

const inputClass =
  'h-8 w-full rounded-lg border border-border bg-background px-2.5 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus:border-primary/60 disabled:opacity-50'
</script>

<template>
  <div class="space-y-5">
    <div class="flex items-center justify-between gap-4 rounded-xl border border-border bg-muted/25 px-4 py-3">
      <div class="flex min-w-0 items-center gap-3">
        <div class="flex size-8 shrink-0 items-center justify-center rounded-lg border border-border bg-background">
          <img
            v-if="!iconFailed"
            :src="OLLAMA_ICON_URL"
            alt="Ollama"
            class="size-4 object-contain"
            @error="iconFailed = true"
          />
          <Cpu v-else class="size-4 text-primary" />
        </div>
        <div class="min-w-0 space-y-0.5">
          <div class="flex flex-wrap items-center gap-2">
            <span class="text-sm font-medium text-foreground">{{ t('ollama.title') }}</span>
            <span
              v-if="displayStatus.state === 'connected'"
              class="inline-flex items-center gap-1 rounded-full bg-emerald-500/12 px-2 py-0.5 text-[10.5px] font-medium text-emerald-600 dark:text-emerald-400"
            >
              <span class="size-1.5 rounded-full bg-emerald-500" />
              <span>{{ t('settings.statusConnected') }}</span>
              <span v-if="displayStatus.version" class="font-mono">v{{ displayStatus.version }}</span>
              <span v-if="typeof displayStatus.latencyMs === 'number'" class="font-mono">
                {{ displayStatus.latencyMs }}ms
              </span>
            </span>
            <span
              v-else-if="displayStatus.state === 'connecting'"
              class="inline-flex items-center gap-1 rounded-full bg-amber-500/12 px-2 py-0.5 text-[10.5px] font-medium text-amber-600 dark:text-amber-400"
            >
              <Loader2 class="size-3 animate-spin" />
              <span>{{ t('settings.statusConnecting') }}</span>
            </span>
            <span
              v-else-if="displayStatus.state === 'error'"
              class="inline-flex items-center gap-1 rounded-full bg-destructive/12 px-2 py-0.5 text-[10.5px] font-medium text-destructive"
            >
              <span class="size-1.5 rounded-full bg-destructive" />
              <span>{{ t('settings.statusError') }}</span>
            </span>
          </div>
          <p class="text-xs text-muted-foreground">{{ t('ollama.desc') }}</p>
        </div>
      </div>
      <Switch v-model="form.enabled" :disabled="!available" />
    </div>

    <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
      <label class="space-y-1 sm:col-span-2">
        <span class="block text-xs font-medium text-foreground">{{ t('ollama.baseUrl') }}</span>
        <input
          v-model="form.baseUrl"
          type="text"
          placeholder="http://127.0.0.1:11434"
          :class="inputClass"
        />
      </label>

      <label class="space-y-1">
        <span class="block text-xs font-medium text-foreground">{{ t('ollama.heartbeat') }}</span>
        <NumberInput
          :model-value="form.heartbeatIntervalSeconds"
          :min="0"
          :max="300"
          :step="5"
          class="w-full"
          @commit="(val) => (form.heartbeatIntervalSeconds = val)"
        />
      </label>
    </div>

    <div class="grid grid-cols-1 gap-3 sm:grid-cols-3">
      <label class="space-y-1 sm:col-span-2">
        <span class="block text-xs font-medium text-foreground">{{ t('ollama.currentModel') }}</span>
        <input
          v-model="form.embeddingModel"
          type="text"
          :placeholder="t('ollama.currentModelPlaceholder')"
          :class="inputClass"
        />
      </label>

      <label class="space-y-1">
        <span class="block text-xs font-medium text-foreground">{{ t('ollama.dimensions') }}</span>
        <input
          :value="form.embeddingDimensions ?? ''"
          type="text"
          readonly
          :placeholder="t('ollama.dimensionsPlaceholder')"
          :class="`${inputClass} font-mono text-muted-foreground`"
        />
      </label>
    </div>

    <div
      v-if="displayStatus.state === 'error' && displayStatus.error"
      class="flex items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/8 px-3.5 py-2.5 text-xs text-destructive"
    >
      <AlertCircle class="mt-0.5 size-4 shrink-0" />
      <p class="break-all text-[11px]">{{ displayStatus.error }}</p>
    </div>

    <div class="space-y-2 rounded-xl border border-border bg-background p-3.5">
      <div class="flex items-center justify-between gap-2">
        <div class="text-xs font-medium text-foreground">{{ t('ollama.installedModels') }}</div>
        <Button variant="outline" size="sm" :disabled="loadingModels" @click="handleRefreshModels">
          <RefreshCw class="size-3.5" :class="loadingModels ? 'animate-spin' : ''" />
          <span>{{ t('ollama.refresh') }}</span>
        </Button>
      </div>

      <div
        v-if="models.length === 0"
        class="rounded-lg border border-dashed border-border px-3 py-4 text-center text-xs text-muted-foreground"
      >
        {{ loadingModels ? t('ollama.loadingModels') : t('ollama.emptyModels') }}
      </div>

      <div v-else class="grid max-h-44 grid-cols-1 gap-1.5 overflow-y-auto pr-0.5 sm:grid-cols-2">
        <button
          v-for="m in models"
          :key="m.name"
          type="button"
          class="flex cursor-pointer items-center justify-between gap-2 rounded-lg border px-2.5 py-2 text-left transition-colors"
          :class="
            isModelSelected(m.name)
              ? 'border-primary bg-primary/8 text-foreground'
              : 'border-border bg-muted/15 text-foreground/85 hover:border-primary/40 hover:bg-muted/35'
          "
          @click="handleSelectModel(m)"
        >
          <div class="min-w-0 flex-1">
            <div class="flex items-center gap-1.5">
              <span class="truncate font-mono text-xs font-medium">{{ m.name }}</span>
              <span
                v-if="m.isEmbedding"
                class="shrink-0 rounded bg-primary/12 px-1 py-px text-[9.5px] font-medium text-primary"
              >
                Embed
              </span>
            </div>
            <div class="mt-0.5 flex items-center gap-2 font-mono text-[10px] text-muted-foreground">
              <span>{{ formatBytes(m.size) }}</span>
              <span v-if="m.parameterSize">{{ m.parameterSize }}</span>
              <span v-if="m.family">{{ m.family }}</span>
            </div>
          </div>
          <Loader2
            v-if="inspectingModel === m.name"
            class="size-3.5 shrink-0 animate-spin text-primary"
          />
          <Check v-else-if="isModelSelected(m.name)" class="size-3.5 shrink-0 text-primary" />
        </button>
      </div>
    </div>

    <div class="space-y-3 rounded-xl border border-border bg-background p-3.5">
      <div class="flex items-center gap-1.5 text-xs font-medium text-foreground">
        <Sparkles class="size-3.5 text-primary" />
        <span>{{ t('ollama.installTitle') }}</span>
      </div>

      <div
        v-if="pullState.running || pullState.status === 'error' || pullState.status === 'success'"
        class="space-y-1.5 rounded-lg border border-border bg-muted/25 px-3 py-2.5 text-xs"
      >
        <div class="flex items-center justify-between gap-2">
          <div class="flex min-w-0 items-center gap-1.5">
            <Loader2 v-if="pullState.running" class="size-3.5 shrink-0 animate-spin text-primary" />
            <CheckCircle2
              v-else-if="pullState.status === 'success'"
              class="size-3.5 shrink-0 text-emerald-500"
            />
            <AlertCircle v-else class="size-3.5 shrink-0 text-destructive" />
            <span class="truncate font-mono font-medium">{{ pullState.model || t('ollama.pullingFallback') }}</span>
            <span class="truncate text-[11px] text-muted-foreground">{{ pullState.status }}</span>
          </div>
          <div class="flex shrink-0 items-center gap-2">
            <span v-if="pullState.total > 0" class="font-mono text-[11px] text-muted-foreground">
              {{ formatBytes(pullState.completed) }} / {{ formatBytes(pullState.total) }} · {{ pullState.percent }}%
            </span>
            <button
              v-if="pullState.running"
              type="button"
              class="inline-flex cursor-pointer items-center gap-0.5 rounded px-1.5 py-0.5 text-[11px] text-destructive hover:bg-destructive/10"
              @click="handleCancelPull"
            >
              <X class="size-3" />
              <span>{{ t('ollama.cancel') }}</span>
            </button>
          </div>
        </div>
        <div v-if="pullState.running" class="h-1.5 w-full overflow-hidden rounded-full bg-muted">
          <div
            class="h-full rounded-full bg-primary transition-all duration-300"
            :style="{ width: `${Math.max(pullState.percent, 4)}%` }"
          />
        </div>
        <p v-if="pullState.error" class="break-all text-[11px] text-destructive">
          {{ pullState.error }}
        </p>
      </div>

      <div class="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <div
          v-for="item in recommendedModels"
          :key="item.name"
          class="flex items-center justify-between gap-2 rounded-lg border border-border bg-muted/15 px-3 py-2"
        >
          <div class="min-w-0">
            <div class="flex items-center gap-1.5">
              <span class="font-mono text-xs font-medium text-foreground">{{ item.name }}</span>
              <span class="rounded bg-muted px-1 py-px font-mono text-[10px] text-muted-foreground">
                {{ item.dimensions }} · {{ item.sizeHint }}
              </span>
            </div>
            <p class="mt-0.5 truncate text-[11px] text-muted-foreground">{{ item.description }}</p>
          </div>
          <Button
            variant="outline"
            size="sm"
            class="h-7 shrink-0 px-2 text-[11px]"
            :disabled="pullState.running || installedModelNames.has(item.name)"
            @click="handlePull(item.name)"
          >
            <Check v-if="installedModelNames.has(item.name)" class="size-3 text-emerald-500" />
            <Download v-else class="size-3" />
            <span>{{ installedModelNames.has(item.name) ? t('ollama.installed') : t('ollama.pull') }}</span>
          </Button>
        </div>
      </div>

      <div class="flex items-center gap-2">
        <input
          v-model="customModelName"
          type="text"
          :placeholder="t('ollama.customModelPlaceholder')"
          :class="inputClass"
          @keydown.enter.prevent="handlePull(customModelName)"
        />
        <Button
          variant="outline"
          size="sm"
          class="shrink-0"
          :disabled="pullState.running || !customModelName.trim()"
          @click="handlePull(customModelName)"
        >
          <Download class="size-3.5" />
          <span>{{ t('ollama.pull') }}</span>
        </Button>
      </div>
    </div>

    <div class="flex items-center justify-end gap-2 pt-1">
      <Button variant="outline" size="sm" :disabled="testingOllama || savingOllama" @click="handleTest">
        <Loader2 v-if="testingOllama" class="size-3.5 animate-spin" />
        <PlugZap v-else class="size-3.5" />
        <span>{{ t('settings.testConnection') }}</span>
      </Button>
      <Button size="sm" :disabled="savingOllama" @click="handleSave">
        <Loader2 v-if="savingOllama" class="size-3.5 animate-spin" />
        <Save v-else class="size-3.5" />
        <span>{{ t('settings.saveConfig') }}</span>
      </Button>
    </div>
  </div>
</template>
