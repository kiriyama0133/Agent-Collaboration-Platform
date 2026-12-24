<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { Button, NumberInput, Switch, toaster } from '@agent/design-system'
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import {
  AlertCircle,
  CheckCircle2,
  Cpu,
  Database,
  Loader2,
  PlugZap,
  Save,
  Scissors,
  ShieldCheck,
  Sparkles,
} from 'lucide-vue-next'
import { useRagI18n } from '../locales'
import {
  DATABASE_ENGINE_LIST,
  getDatabaseEngineMeta,
  useRagDatabase,
  type DatabaseEngine,
  type RagDatabaseConfig,
  type RagDatabaseStatus,
} from '../services/ragDatabase'
import DatabaseIcon from './DatabaseIcon.vue'
import RagChunkingSettingsPane from './RagChunkingSettingsPane.vue'
import RagOllamaSettingsPane from './RagOllamaSettingsPane.vue'

type RagSettingsTab = 'database' | 'ollama' | 'chunking'
const activeTab = ref<RagSettingsTab>('database')

const { t } = useRagI18n()
const host = useRemoteHost()
const {
  config,
  status,
  saving,
  testing,
  available,
  loadAll,
  saveConfig,
  testConnection,
  subscribeStatusPolling,
} = useRagDatabase(host?.ipc.maf)

const form = reactive<RagDatabaseConfig>({ ...config.value })
const testResult = ref<RagDatabaseStatus | null>(null)
const userToggledEnabled = ref(false)
let stopPolling: (() => void) | null = null

function handleEnabledToggle(next: boolean) {
  userToggledEnabled.value = true
  form.enabled = next
}

function syncFromStore(source: RagDatabaseConfig) {
  form.enabled = source.enabled
  form.engine = source.engine
  form.host = source.host
  form.port = source.port
  form.database = source.database
  form.username = source.username
  form.password = ''
  form.hasPassword = source.hasPassword
  form.ssl = source.ssl
  form.pgvectorEnabled = source.pgvectorEnabled
  form.heartbeatIntervalSeconds = source.heartbeatIntervalSeconds
}

watch(
  config,
  (next) => {
    syncFromStore(next)
  },
  { immediate: true }
)

onMounted(() => {
  void loadAll()
  stopPolling = subscribeStatusPolling()
})

onBeforeUnmount(() => {
  stopPolling?.()
  stopPolling = null
})

function selectEngine(engine: DatabaseEngine) {
  if (form.engine === engine) return
  const meta = getDatabaseEngineMeta(engine)
  form.engine = engine
  form.port = meta.defaultPort
  form.database = meta.defaultDatabase
  if (meta.authMode === 'sql') {
    form.username = form.username || 'postgres'
  }
  testResult.value = null
}

const activeMeta = computed(() => getDatabaseEngineMeta(form.engine))
const isLocalFile = computed(() => activeMeta.value.authMode === 'local')
const isSqlAuth = computed(() => activeMeta.value.authMode === 'sql')
const isPostgres = computed(() => form.engine === 'pgvector')
const displayStatus = computed(() => testResult.value ?? status.value)

async function handleTest() {
  const result = await testConnection({ ...form })
  testResult.value = result

  if (result.state === 'connected') {
    if (!form.enabled && !userToggledEnabled.value) {
      form.enabled = true
    }
    toaster.create({
      type: result.error ? 'warning' : 'success',
      title: result.error ? t('settings.toastDbConnectedWarn') : t('settings.toastDbConnected'),
      description:
        result.error ??
        [
          result.serverVersion,
          result.pgvectorVersion ? `pgvector v${result.pgvectorVersion}` : null,
          typeof result.latencyMs === 'number' ? `${result.latencyMs}ms` : null,
        ]
          .filter(Boolean)
          .join(' · '),
    })
  } else {
    toaster.create({
      type: 'error',
      title: t('settings.toastDbFailed'),
      description: result.error ?? t('settings.toastDbFailedDesc'),
    })
  }
}

async function handleSave() {
  if (!form.enabled && !userToggledEnabled.value && status.value.state === 'unconfigured') {
    form.enabled = true
  }
  const saved = await saveConfig({ ...form })
  if (!saved) return
  userToggledEnabled.value = false
  testResult.value = null
  toaster.create({
    type: 'success',
    title: t('settings.toastDbSaved'),
    description: form.enabled
      ? t('settings.toastDbSavedConnecting')
      : t('settings.toastDbSavedDisabled'),
  })
}

const inputClass =
  'h-8 w-full rounded-lg border border-border bg-background px-2.5 text-xs text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus:border-primary/60 disabled:opacity-50'
</script>

<template>
  <div class="flex flex-col">
    <div class="flex items-center gap-1 border-b border-border px-6 pt-3">
      <button
        type="button"
        class="inline-flex cursor-pointer items-center gap-1.5 border-b-2 px-3 pb-2.5 text-xs font-medium transition-colors"
        :class="
          activeTab === 'database'
            ? 'border-primary text-foreground'
            : 'border-transparent text-muted-foreground hover:text-foreground'
        "
        @click="activeTab = 'database'"
      >
        <Database class="size-3.5" />
        <span>{{ t('settings.tabDatabase') }}</span>
      </button>

      <button
        type="button"
        class="inline-flex cursor-pointer items-center gap-1.5 border-b-2 px-3 pb-2.5 text-xs font-medium transition-colors"
        :class="
          activeTab === 'ollama'
            ? 'border-primary text-foreground'
            : 'border-transparent text-muted-foreground hover:text-foreground'
        "
        @click="activeTab = 'ollama'"
      >
        <Cpu class="size-3.5" />
        <span>{{ t('settings.tabOllama') }}</span>
      </button>

      <button
        type="button"
        class="inline-flex cursor-pointer items-center gap-1.5 border-b-2 px-3 pb-2.5 text-xs font-medium transition-colors"
        :class="
          activeTab === 'chunking'
            ? 'border-primary text-foreground'
            : 'border-transparent text-muted-foreground hover:text-foreground'
        "
        @click="activeTab = 'chunking'"
      >
        <Scissors class="size-3.5" />
        <span>{{ t('settings.tabChunking') }}</span>
      </button>
    </div>

    <div class="px-6 py-5">
      <p
        v-if="!available"
        class="rounded-xl border border-dashed border-border px-4 py-3 text-xs text-muted-foreground"
      >
        {{ t('settings.desktopOnly') }}
      </p>

      <div v-else-if="activeTab === 'database'" class="space-y-5">
        <div class="flex items-center justify-between gap-4 rounded-xl border border-border bg-muted/25 px-4 py-3">
          <div class="min-w-0 space-y-0.5">
            <div class="flex items-center gap-2">
              <span class="text-sm font-medium text-foreground">{{ t('settings.dbTitle') }}</span>
              <span
                v-if="displayStatus.state === 'connected'"
                class="inline-flex items-center gap-1 rounded-full bg-emerald-500/12 px-2 py-0.5 text-[10.5px] font-medium text-emerald-600 dark:text-emerald-400"
              >
                <span class="size-1.5 rounded-full bg-emerald-500" />
                <span>{{ t('settings.statusConnected') }}</span>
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
            <p class="text-xs text-muted-foreground">{{ t('settings.dbDesc') }}</p>
          </div>
          <Switch
            :model-value="form.enabled"
            :disabled="!available"
            @update:model-value="handleEnabledToggle"
          />
        </div>

        <div class="space-y-2">
          <span class="block text-xs font-medium text-foreground">{{ t('settings.engineLabel') }}</span>
          <div class="grid grid-cols-3 gap-2">
            <button
              v-for="item in DATABASE_ENGINE_LIST"
              :key="item.id"
              type="button"
              class="flex cursor-pointer items-center gap-2.5 rounded-xl border px-3 py-2.5 text-left transition-colors"
              :class="
                form.engine === item.id
                  ? 'border-primary bg-primary/8 text-foreground shadow-2xs'
                  : 'border-border bg-background text-muted-foreground hover:border-primary/40 hover:text-foreground'
              "
              @click="selectEngine(item.id)"
            >
              <DatabaseIcon :engine="item.id" size-class="size-5" />
              <div class="min-w-0 flex-1">
                <div class="truncate text-xs font-medium text-foreground">{{ item.label }}</div>
                <div v-if="item.badge" class="mt-0.5 inline-flex items-center gap-0.5 font-mono text-[10px] text-primary">
                  <Sparkles class="size-2.5" />
                  <span>{{ item.badge }}</span>
                </div>
                <div v-else-if="item.defaultPort > 0" class="font-mono text-[10px] text-muted-foreground">
                  :{{ item.defaultPort }}
                </div>
                <div v-else class="text-[10px] text-muted-foreground">{{ t('settings.localFile') }}</div>
              </div>
            </button>
          </div>
        </div>

        <div class="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <label v-if="!isLocalFile" class="space-y-1">
            <span class="block text-xs font-medium text-foreground">{{ t('settings.host') }}</span>
            <input v-model="form.host" type="text" placeholder="127.0.0.1" :class="inputClass" />
          </label>

          <label v-if="!isLocalFile" class="space-y-1">
            <span class="block text-xs font-medium text-foreground">{{ t('settings.port') }}</span>
            <NumberInput
              :model-value="form.port"
              :min="1"
              :max="65535"
              :step="1"
              class="w-full"
              @commit="(val) => (form.port = val)"
            />
          </label>

          <label :class="isLocalFile ? 'sm:col-span-2 space-y-1' : 'space-y-1'">
            <span class="block text-xs font-medium text-foreground">
              {{
                isLocalFile
                  ? t('settings.filePath')
                  : isSqlAuth
                    ? t('settings.databaseName')
                    : t('settings.collectionName')
              }}
            </span>
            <input
              v-model="form.database"
              type="text"
              :placeholder="isLocalFile ? 'E:\\data\\rag-vec.db' : activeMeta.defaultDatabase"
              :class="inputClass"
            />
          </label>

          <label class="space-y-1">
            <span class="block text-xs font-medium text-foreground">{{ t('settings.heartbeat') }}</span>
            <NumberInput
              :model-value="form.heartbeatIntervalSeconds"
              :min="0"
              :max="300"
              :step="5"
              class="w-full"
              @commit="(val) => (form.heartbeatIntervalSeconds = val)"
            />
            <span class="block text-[11px] text-muted-foreground">{{ t('settings.heartbeatHint') }}</span>
          </label>

          <label v-if="isSqlAuth" class="space-y-1">
            <span class="block text-xs font-medium text-foreground">{{ t('settings.username') }}</span>
            <input v-model="form.username" type="text" placeholder="postgres" :class="inputClass" />
          </label>

          <label v-if="!isLocalFile" :class="isSqlAuth ? 'space-y-1' : 'sm:col-span-2 space-y-1'">
            <span class="block text-xs font-medium text-foreground">
              {{ isSqlAuth ? t('settings.password') : t('settings.apiKey') }}
            </span>
            <input
              v-model="form.password"
              type="password"
              autocomplete="new-password"
              :placeholder="
                form.hasPassword
                  ? t('settings.secretSavedPlaceholder')
                  : isSqlAuth
                    ? t('settings.passwordPlaceholder')
                    : t('settings.apiKeyPlaceholder')
              "
              :class="inputClass"
            />
          </label>
        </div>

        <div v-if="!isLocalFile" class="space-y-2.5 rounded-xl border border-border bg-background p-3.5">
          <div v-if="isPostgres" class="flex items-center justify-between gap-4">
            <div class="min-w-0">
              <div class="flex items-center gap-1.5 text-xs font-medium text-foreground">
                <Sparkles class="size-3.5 text-primary" />
                <span>{{ t('settings.pgvectorTitle') }}</span>
              </div>
              <p class="mt-0.5 text-[11px] text-muted-foreground">{{ t('settings.pgvectorDesc') }}</p>
            </div>
            <Switch v-model="form.pgvectorEnabled" />
          </div>

          <div
            class="flex items-center justify-between gap-4"
            :class="isPostgres ? 'border-t border-border/70 pt-2.5' : ''"
          >
            <div class="min-w-0">
              <div class="flex items-center gap-1.5 text-xs font-medium text-foreground">
                <ShieldCheck class="size-3.5 text-muted-foreground" />
                <span>{{ t('settings.sslTitle') }}</span>
              </div>
              <p class="mt-0.5 text-[11px] text-muted-foreground">{{ t('settings.sslDesc') }}</p>
            </div>
            <Switch v-model="form.ssl" />
          </div>
        </div>

        <div
          v-if="displayStatus.state === 'connected' || displayStatus.state === 'error'"
          class="flex items-start gap-2 rounded-xl border px-3.5 py-2.5 text-xs"
          :class="
            displayStatus.state === 'connected' && !displayStatus.error
              ? 'border-emerald-500/30 bg-emerald-500/8 text-emerald-700 dark:text-emerald-300'
              : displayStatus.state === 'connected' && displayStatus.error
                ? 'border-amber-500/30 bg-amber-500/8 text-amber-700 dark:text-amber-300'
                : 'border-destructive/30 bg-destructive/8 text-destructive'
          "
        >
          <CheckCircle2
            v-if="displayStatus.state === 'connected' && !displayStatus.error"
            class="mt-0.5 size-4 shrink-0"
          />
          <AlertCircle v-else class="mt-0.5 size-4 shrink-0" />
          <div class="min-w-0 space-y-0.5">
            <div class="font-medium">
              <template v-if="displayStatus.state === 'connected'">
                {{ displayStatus.serverVersion || displayStatus.engine }}
                <span
                  v-if="displayStatus.pgvectorVersion"
                  class="ml-1.5 rounded bg-primary/15 px-1.5 py-0.5 font-mono text-[10px] text-primary"
                >
                  pgvector {{ displayStatus.pgvectorVersion }}
                </span>
                <span v-if="typeof displayStatus.latencyMs === 'number'" class="ml-1.5 font-mono opacity-80">
                  {{ displayStatus.latencyMs }}ms
                </span>
              </template>
              <template v-else>{{ t('settings.statusError') }}</template>
            </div>
            <p v-if="displayStatus.error" class="break-all text-[11px] opacity-90">
              {{ displayStatus.error }}
            </p>
          </div>
        </div>

        <div class="flex items-center justify-end gap-2 pt-1">
          <Button variant="outline" size="sm" :disabled="testing || saving" @click="handleTest">
            <Loader2 v-if="testing" class="size-3.5 animate-spin" />
            <PlugZap v-else class="size-3.5" />
            <span>{{ t('settings.testConnection') }}</span>
          </Button>
          <Button size="sm" :disabled="saving" @click="handleSave">
            <Loader2 v-if="saving" class="size-3.5 animate-spin" />
            <Save v-else class="size-3.5" />
            <span>{{ t('settings.saveConfig') }}</span>
          </Button>
        </div>
      </div>

      <RagOllamaSettingsPane v-else-if="activeTab === 'ollama'" />
      <RagChunkingSettingsPane v-else />
    </div>
  </div>
</template>
