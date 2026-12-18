<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Cpu, Plug, Search, SlidersHorizontal } from 'lucide-vue-next'
import { NumberInput, Switch, Tabs, toaster, type TabItem } from '@agent/design-system'
import { McpSettingsPanel, type McpServerPreset } from '@kiriyama-agent/remote-sdk/ui'
import {
  AGENT_LIMITS_BOUNDS,
  DEFAULT_AGENT_LIMITS,
  type SettingsBridge,
} from '@agent/platform'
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
const lastCustomTokens = ref<number>(AGENT_LIMITS_BOUNDS.maxContextTokens.defaultEnabled)
const saving = ref(false)

const contextCapEnabled = computed(() => maxContextTokens.value > 0)

function getSettingsBridge(): SettingsBridge | undefined {
  if (typeof window === 'undefined') return undefined
  return (window as { agentBridge?: { settings?: SettingsBridge } }).agentBridge?.settings
}

onMounted(async () => {
  const bridge = getSettingsBridge()
  if (bridge) {
    try {
      const all = await bridge.get()
      maxRounds.value = all.agent?.maxRounds ?? DEFAULT_AGENT_LIMITS.maxRounds
      const currentBudget = all.agent?.maxContextTokens ?? DEFAULT_AGENT_LIMITS.maxContextTokens
      maxContextTokens.value = currentBudget
      if (currentBudget > 0) lastCustomTokens.value = currentBudget
    } catch {
      // 忽略首次读取失败
    }
  }
})

async function commitRounds(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const bridge = getSettingsBridge()
    if (bridge) {
      const updated = await bridge.update({
        agent: {
          maxRounds: value,
          maxContextTokens: maxContextTokens.value,
        },
      })
      maxRounds.value = updated.agent.maxRounds
    } else {
      maxRounds.value = value
    }
    toaster.success({ title: `已更新单轮最大对话轮数为 ${maxRounds.value} 轮` })
  } finally {
    saving.value = false
  }
}

async function persistContextTokens(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const bridge = getSettingsBridge()
    if (bridge) {
      const updated = await bridge.update({
        agent: {
          maxRounds: maxRounds.value,
          maxContextTokens: value,
        },
      })
      maxContextTokens.value = updated.agent.maxContextTokens
    } else {
      maxContextTokens.value = value <= 0 ? 0 : Math.round(value)
    }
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
      </div>
    </template>
  </Tabs>
</template>
