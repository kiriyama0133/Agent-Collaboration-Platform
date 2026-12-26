<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Cpu, Eye, EyeOff, Loader2, Plug, Search, SlidersHorizontal } from 'lucide-vue-next'
import { Button, NumberInput, Switch, Tabs, toaster, type TabItem } from '@agent/design-system'
import { McpSettingsPanel, type McpServerPreset } from '@kiriyama-agent/remote-sdk/ui'
import type { MafSummaryAiConfigDto } from '@agent/platform'
import {
  AGENT_LIMITS_BOUNDS,
  DEFAULT_AGENT_LIMITS,
  loadAgentLimits,
  saveAgentLimits,
  type SummaryModelMode,
} from '../composables/useAgentLimits'
import {
  MODEL_PROVIDERS,
  findProvider,
  type ModelProviderId,
} from '../constants/modelProviders'
import { bindMafRuntime, getMafClient } from '../services/mafRuntime'
import ModelSection from './settings/ModelSection.vue'
import SearchSection from './settings/SearchSection.vue'

bindMafRuntime()

const AGENT_MCP_PRESETS: McpServerPreset[] = [
  {
    id: 'builtin-webmcp-devtools',
    name: 'WebMCP DevTools',
    description:
      '默认内置官方 Chrome DevTools + WebMCP 套件（chrome-devtools-mcp）：支持页面导航、DOM/CSS/控制台/网络诊断、实时截图与页面内 navigator.modelContext WebMCP 工具调用。',
    transport: 'stdio',
    command: 'npx',
    args: [
      '-y',
      'chrome-devtools-mcp@latest',
      '--categoryExperimentalWebmcp',
      '--categoryExperimentalThirdParty',
      '--chrome-arg=--enable-features=WebMCP',
      '--no-usage-statistics',
    ],
    builtin: true,
  },
  {
    id: 'preset-host-webmcp-dev',
    name: 'Host Renderer WebMCP (Dev)',
    description:
      '连接当前工作台开发态诊断端点（http://localhost:3000/__webmcp/mcp），用于检视微应用路由、Pinia 状态与虚拟滚动性能。',
    transport: 'streamable-http',
    endpoint: 'http://localhost:3000/__webmcp/mcp',
  },
]

const CONTEXT_PRESETS = [
  { label: '32K', value: 32_000 },
  { label: '64K', value: 64_000 },
  { label: '128K', value: 128_000 },
  { label: '200K', value: 200_000 },
  { label: '1M', value: 1_000_000 },
] as const

const subTab = ref<'limits' | 'model' | 'search' | 'mcp'>('model')
const subTabItems: TabItem[] = [
  { value: 'model', label: '模型配置', icon: Cpu },
  { value: 'mcp', label: 'MCP 工具', icon: Plug },
  { value: 'search', label: '搜索配置', icon: Search },
  { value: 'limits', label: '运行约束', icon: SlidersHorizontal },
]

const maxRounds = ref(DEFAULT_AGENT_LIMITS.maxRounds)
const maxContextTokens = ref(DEFAULT_AGENT_LIMITS.maxContextTokens)
const enableSummarization = ref(DEFAULT_AGENT_LIMITS.enableSummarization)
const compressionThresholdTokens = ref(DEFAULT_AGENT_LIMITS.compressionThresholdTokens)
const summaryModelMode = ref<SummaryModelMode>(DEFAULT_AGENT_LIMITS.summaryModelMode)
const lastCustomTokens = ref<number>(AGENT_LIMITS_BOUNDS.maxContextTokens.defaultEnabled)
const saving = ref(false)

const summaryProviderId = ref<ModelProviderId>('openai')
const summaryEndpoint = ref('')
const summaryModelId = ref('')
const summaryApiKey = ref('')
const showSummaryApiKey = ref(false)
const savingSummaryModel = ref(false)
const storedSummaryAi = ref<MafSummaryAiConfigDto | null>(null)

const fieldClass =
  'h-9 w-full rounded-md border border-input bg-background px-3 text-sm text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25'

const contextCapEnabled = computed(() => maxContextTokens.value > 0)
const keepsStoredSummaryKey = computed(() => {
  const prev = storedSummaryAi.value?.endpoint?.trim().toLowerCase().replace(/\/+$/, '') ?? ''
  const next = summaryEndpoint.value.trim().toLowerCase().replace(/\/+$/, '')
  return Boolean(storedSummaryAi.value?.hasApiKey) && prev.length > 0 && prev === next
})
const canApplySummaryModel = computed(
  () =>
    !savingSummaryModel.value &&
    summaryEndpoint.value.trim().length > 0 &&
    summaryModelId.value.trim().length > 0 &&
    (summaryApiKey.value.trim().length > 0 || keepsStoredSummaryKey.value)
)

function adoptSummaryAi(config?: MafSummaryAiConfigDto | null) {
  if (!config) return
  storedSummaryAi.value = config
  summaryEndpoint.value = config.endpoint ?? ''
  summaryModelId.value = config.modelId ?? ''
  if (config.mode === 'custom' || config.mode === 'follow_primary') {
    summaryModelMode.value = config.mode
    saveAgentLimits({ summaryModelMode: config.mode })
  }
  const normalized = (config.endpoint ?? '').trim().toLowerCase().replace(/\/+$/, '')
  const matched = MODEL_PROVIDERS.find(
    (item) => item.endpoint && item.endpoint.trim().toLowerCase().replace(/\/+$/, '') === normalized
  )
  summaryProviderId.value = matched?.id ?? 'custom'
}

onMounted(async () => {
  const limits = loadAgentLimits()
  maxRounds.value = limits.maxRounds
  maxContextTokens.value = limits.maxContextTokens
  enableSummarization.value = limits.enableSummarization
  compressionThresholdTokens.value = limits.compressionThresholdTokens
  summaryModelMode.value = limits.summaryModelMode
  if (limits.maxContextTokens > 0) lastCustomTokens.value = limits.maxContextTokens

  const client = getMafClient()
  if (client.bridge.isAvailable) {
    try {
      const snapshot = await client.snapshot()
      adoptSummaryAi(snapshot.summaryAi)
    } catch {
      // 忽略快照拉取异常，保持本地默认值
    }
  }
})

async function commitRounds(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const updated = saveAgentLimits({ maxRounds: value, maxContextTokens: maxContextTokens.value })
    maxRounds.value = updated.maxRounds
    toaster.success({ title: `已更新单轮最大对话轮数为 ${maxRounds.value} 轮` })
  } finally {
    saving.value = false
  }
}

async function persistContextTokens(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const updated = saveAgentLimits({ maxRounds: maxRounds.value, maxContextTokens: value })
    maxContextTokens.value = updated.maxContextTokens
    compressionThresholdTokens.value = updated.compressionThresholdTokens
    if (maxContextTokens.value > 0) {
      lastCustomTokens.value = maxContextTokens.value
      toaster.success({
        title: `已设置 Agent 上下文 Token 上限为 ${maxContextTokens.value.toLocaleString()}`,
      })
    } else {
      toaster.success({ title: '已关闭 Agent 本地上下文上限（交由模型原生上下文窗口决定）' })
    }
  } finally {
    saving.value = false
  }
}

function onToggleContextCap(enabled: boolean) {
  void persistContextTokens(enabled ? lastCustomTokens.value : 0)
}

function onToggleSummarization(enabled: boolean) {
  const updated = saveAgentLimits({ enableSummarization: enabled })
  enableSummarization.value = updated.enableSummarization
  toaster.success({
    title: enabled ? '已开启长对话自动摘要压缩' : '已关闭长对话自动摘要压缩',
  })
}

function commitCompressionThreshold(value: number) {
  if (!Number.isFinite(value)) return
  const updated = saveAgentLimits({ compressionThresholdTokens: value })
  compressionThresholdTokens.value = updated.compressionThresholdTokens
  toaster.success({
    title:
      updated.compressionThresholdTokens > 0
        ? `已设置摘要触发阈值为 ${updated.compressionThresholdTokens.toLocaleString()} Tokens`
        : '已恢复摘要触发阈值为自动（有效预算的 75%）',
  })
}

async function selectSummaryModelMode(mode: SummaryModelMode) {
  summaryModelMode.value = mode
  saveAgentLimits({ summaryModelMode: mode })
  if (mode === 'follow_primary') {
    const client = getMafClient()
    if (client.bridge.isAvailable) {
      try {
        const saved = await client.invoke<MafSummaryAiConfigDto>('Settings.configureSummaryAi', {
          mode: 'follow_primary',
        })
        adoptSummaryAi(saved)
      } catch {
        // 忽略同步错误
      }
    }
    toaster.success({ title: '摘要模型已切换为跟随主模型' })
  }
}

function selectSummaryProvider(id: ModelProviderId) {
  summaryProviderId.value = id
  const selected = findProvider(id)
  if (selected.endpoint) summaryEndpoint.value = selected.endpoint
  if (selected.modelId) summaryModelId.value = selected.modelId
}

async function applySummaryModel() {
  if (!canApplySummaryModel.value) return
  savingSummaryModel.value = true
  try {
    const saved = await getMafClient().invoke<MafSummaryAiConfigDto>('Settings.configureSummaryAi', {
      mode: 'custom',
      endpoint: summaryEndpoint.value.trim(),
      apiKey: summaryApiKey.value.trim(),
      modelId: summaryModelId.value.trim(),
    })
    adoptSummaryAi(saved)
    summaryApiKey.value = ''
    toaster.success({
      title: '已保存自定义摘要模型配置',
      description: `${saved.endpoint} · ${saved.modelId}`,
    })
  } catch (error) {
    toaster.create({
      type: 'error',
      title: '保存摘要模型失败',
      description: error instanceof Error ? error.message : String(error),
      duration: 8000,
    })
  } finally {
    savingSummaryModel.value = false
  }
}
</script>

<template>
  <Tabs v-model="subTab" :items="subTabItems" list-class="px-6 pt-2">
    <template #model>
      <ModelSection v-if="subTab === 'model'" />
    </template>

    <template #mcp>
      <McpSettingsPanel v-if="subTab === 'mcp'" :client="getMafClient()" :presets="AGENT_MCP_PRESETS" />
    </template>

    <template #search>
      <SearchSection v-if="subTab === 'search'" />
    </template>

    <template #limits>
      <div class="space-y-6 p-6">
        <label class="flex items-start justify-between gap-6">
          <span class="min-w-0 space-y-1">
            <span class="block text-sm font-medium text-foreground">单轮最大对话轮数</span>
            <span class="block text-xs leading-relaxed text-muted-foreground">
              Agent 单次任务允许模型连续调用工具与往返推理的最大轮次（{{ AGENT_LIMITS_BOUNDS.maxRounds.min }}–{{ AGENT_LIMITS_BOUNDS.maxRounds.max }} 轮）。
            </span>
          </span>
          <span class="flex shrink-0 items-center gap-1.5 pt-0.5">
            <NumberInput
              :model-value="maxRounds"
              :min="AGENT_LIMITS_BOUNDS.maxRounds.min"
              :max="AGENT_LIMITS_BOUNDS.maxRounds.max"
              :step="1"
              :disabled="saving"
              class="w-28"
              @commit="commitRounds"
            />
            <span class="w-6 text-xs text-muted-foreground">轮</span>
          </span>
        </label>

        <div class="space-y-4 border-t border-border/70 pt-5">
          <div class="flex items-start justify-between gap-6">
            <div class="min-w-0 space-y-1">
              <span class="block text-sm font-medium text-foreground">启用上下文 Token 上限</span>
              <span class="block text-xs leading-relaxed text-muted-foreground">
                默认关闭（不设上限），直接交由模型的原生上下文窗口决定；开启后将自动按轮裁剪较早上下文并在超限时拦截。
              </span>
            </div>
            <Switch
              :model-value="contextCapEnabled"
              :disabled="saving"
              aria-label="启用上下文 Token 上限"
              class="pt-0.5"
              @update:model-value="onToggleContextCap"
            />
          </div>

          <div
            v-if="contextCapEnabled"
            class="space-y-3 rounded-lg border border-border/70 bg-muted/30 p-4"
          >
            <div class="flex items-center justify-between gap-4">
              <span class="text-xs font-medium text-foreground">最大输入上下文预算</span>
              <span class="flex shrink-0 items-center gap-1.5">
                <NumberInput
                  :model-value="maxContextTokens"
                  :min="AGENT_LIMITS_BOUNDS.maxContextTokens.minEnabled"
                  :max="AGENT_LIMITS_BOUNDS.maxContextTokens.max"
                  :step="4000"
                  :disabled="saving"
                  class="w-36"
                  @commit="persistContextTokens"
                />
                <span class="text-xs text-muted-foreground">Tokens</span>
              </span>
            </div>

            <div class="flex flex-wrap items-center gap-1.5">
              <span class="me-1 text-[11px] text-muted-foreground">快捷预设：</span>
              <button
                v-for="preset in CONTEXT_PRESETS"
                :key="preset.value"
                type="button"
                :disabled="saving"
                class="h-6 cursor-pointer rounded-md border px-2 font-mono text-[11px] transition-colors disabled:opacity-50"
                :class="
                  maxContextTokens === preset.value
                    ? 'border-primary bg-primary/10 font-medium text-primary'
                    : 'border-border bg-card text-muted-foreground hover:border-primary/40 hover:text-foreground'
                "
                @click="persistContextTokens(preset.value)"
              >
                {{ preset.label }}
              </button>
            </div>
          </div>
        </div>

        <div class="space-y-4 border-t border-border/70 pt-5">
          <div class="flex items-start justify-between gap-6">
            <div class="min-w-0 space-y-1">
              <span class="block text-sm font-medium text-foreground">长对话自动摘要压缩</span>
              <span class="block text-xs leading-relaxed text-muted-foreground">
                当上下文 Token 达到压缩阈值时，自动生成持久化增量摘要并保留最近对话，原始历史记录完整保留在本地数据库中。
              </span>
            </div>
            <Switch
              :model-value="enableSummarization"
              aria-label="启用长对话自动摘要压缩"
              class="pt-0.5"
              @update:model-value="onToggleSummarization"
            />
          </div>

          <div
            v-if="enableSummarization"
            class="space-y-4 rounded-lg border border-border/70 bg-muted/30 p-4"
          >
            <div class="flex items-center justify-between gap-4">
              <div class="min-w-0 space-y-0.5">
                <span class="block text-xs font-medium text-foreground">压缩触发阈值</span>
                <span class="block text-[11px] text-muted-foreground">
                  设为 0 时默认按上下文预算的 75% 自动触发。
                </span>
              </div>
              <span class="flex shrink-0 items-center gap-1.5">
                <NumberInput
                  :model-value="compressionThresholdTokens"
                  :min="0"
                  :max="maxContextTokens > 0 ? maxContextTokens : AGENT_LIMITS_BOUNDS.compressionThresholdTokens.max"
                  :step="2000"
                  class="w-36"
                  @commit="commitCompressionThreshold"
                />
                <span class="text-xs text-muted-foreground">Tokens</span>
              </span>
            </div>

            <div class="space-y-2.5 border-t border-border/60 pt-3">
              <span class="block text-xs font-medium text-foreground">摘要模型策略</span>
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  class="h-8 cursor-pointer rounded-md border px-3 text-xs transition-colors"
                  :class="
                    summaryModelMode === 'follow_primary'
                      ? 'border-primary bg-primary/10 font-medium text-primary'
                      : 'border-border bg-card text-muted-foreground hover:text-foreground'
                  "
                  @click="selectSummaryModelMode('follow_primary')"
                >
                  跟随主模型
                </button>
                <button
                  type="button"
                  class="h-8 cursor-pointer rounded-md border px-3 text-xs transition-colors"
                  :class="
                    summaryModelMode === 'custom'
                      ? 'border-primary bg-primary/10 font-medium text-primary'
                      : 'border-border bg-card text-muted-foreground hover:text-foreground'
                  "
                  @click="selectSummaryModelMode('custom')"
                >
                  自定义摘要模型
                </button>
              </div>

              <div v-if="summaryModelMode === 'custom'" class="space-y-3 pt-1">
                <div class="flex flex-wrap gap-1.5">
                  <button
                    v-for="item in MODEL_PROVIDERS"
                    :key="item.id"
                    type="button"
                    class="h-6 cursor-pointer rounded-md border px-2 text-[11px] transition-colors"
                    :class="
                      summaryProviderId === item.id
                        ? 'border-primary bg-primary/10 font-medium text-primary'
                        : 'border-border bg-card text-muted-foreground hover:text-foreground'
                    "
                    @click="selectSummaryProvider(item.id)"
                  >
                    {{ item.id === 'custom' ? '自定义' : item.name }}
                  </button>
                </div>

                <div class="space-y-1">
                  <label class="block text-xs text-muted-foreground">Base URL</label>
                  <input
                    v-model="summaryEndpoint"
                    type="url"
                    spellcheck="false"
                    autocomplete="off"
                    :class="fieldClass"
                    placeholder="https://api.openai.com/v1"
                  />
                </div>

                <div class="space-y-1">
                  <label class="block text-xs text-muted-foreground">API Key</label>
                  <div class="relative">
                    <input
                      v-model="summaryApiKey"
                      :type="showSummaryApiKey ? 'text' : 'password'"
                      spellcheck="false"
                      autocomplete="off"
                      :class="[fieldClass, 'pr-9 font-mono']"
                      :placeholder="keepsStoredSummaryKey ? '••••••••••••••••' : 'sk-...'"
                    />
                    <button
                      type="button"
                      class="absolute inset-y-0 right-0 flex w-9 cursor-pointer items-center justify-center text-muted-foreground hover:text-foreground"
                      @click="showSummaryApiKey = !showSummaryApiKey"
                    >
                      <EyeOff v-if="showSummaryApiKey" class="size-4" />
                      <Eye v-else class="size-4" />
                    </button>
                  </div>
                </div>

                <div class="space-y-1">
                  <label class="block text-xs text-muted-foreground">模型 ID</label>
                  <input
                    v-model="summaryModelId"
                    type="text"
                    spellcheck="false"
                    autocomplete="off"
                    :class="[fieldClass, 'font-mono']"
                    placeholder="gpt-4o-mini"
                  />
                </div>

                <div class="flex items-center justify-between pt-1">
                  <span class="text-[11px] text-muted-foreground">
                    <template v-if="storedSummaryAi?.hasApiKey && storedSummaryAi?.modelId">
                      已配置：{{ storedSummaryAi.modelId }}
                    </template>
                    <template v-else>未保存自定义摘要模型</template>
                  </span>
                  <Button size="sm" :disabled="!canApplySummaryModel" @click="applySummaryModel">
                    <Loader2 v-if="savingSummaryModel" class="size-3.5 animate-spin" />
                    保存摘要模型
                  </Button>
                </div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </template>
  </Tabs>
</template>
