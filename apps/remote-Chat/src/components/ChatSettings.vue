<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Cpu, Plug, Search, SlidersHorizontal } from 'lucide-vue-next'
import { NumberInput, Switch, Tabs, toaster, type TabItem } from '@agent/design-system'
import { McpSettingsPanel } from '@kiriyama-agent/remote-sdk/ui'
import {
  AGENT_LIMITS_BOUNDS,
  DEFAULT_CHAT_LIMITS,
  type SettingsBridge,
} from '@agent/platform'
import { bindMafRuntime, getMafClient } from '../services/mafRuntime'
import ModelSection from './settings/ModelSection.vue'
import SearchSection from './settings/SearchSection.vue'

bindMafRuntime()

const CONTEXT_PRESETS = [
  { label: '32K', value: 32_000 },
  { label: '64K', value: 64_000 },
  { label: '128K', value: 128_000 },
  { label: '200K', value: 200_000 },
  { label: '1M', value: 1_000_000 },
] as const

const subTab = ref<'model' | 'mcp' | 'search' | 'limits'>('model')
const subTabItems: TabItem[] = [
  { value: 'model', label: '模型配置', icon: Cpu },
  { value: 'mcp', label: 'MCP 工具', icon: Plug },
  { value: 'search', label: '搜索配置', icon: Search },
  { value: 'limits', label: '上下文约束', icon: SlidersHorizontal },
]

const maxContextTokens = ref(DEFAULT_CHAT_LIMITS.maxContextTokens)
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
      const current = all.chat?.maxContextTokens ?? DEFAULT_CHAT_LIMITS.maxContextTokens
      maxContextTokens.value = current
      if (current > 0) lastCustomTokens.value = current
    } catch {
      // 忽略首次读取失败
    }
  }
})

async function persistContextTokens(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const bridge = getSettingsBridge()
    if (bridge) {
      const updated = await bridge.update({ chat: { maxContextTokens: value } })
      maxContextTokens.value = updated.chat.maxContextTokens
    } else {
      maxContextTokens.value = value <= 0 ? 0 : Math.round(value)
    }
    if (maxContextTokens.value > 0) {
      lastCustomTokens.value = maxContextTokens.value
      toaster.success({
        title: `已设置上下文 Token 上限为 ${maxContextTokens.value.toLocaleString()}`,
      })
    } else {
      toaster.success({ title: '已关闭本地上下文上限（交由模型原生上下文窗口决定）' })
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
      <McpSettingsPanel v-if="subTab === 'mcp'" :client="getMafClient()" />
    </template>

    <template #search>
      <SearchSection v-if="subTab === 'search'" />
    </template>

    <template #limits>
      <div class="space-y-5 p-6">
        <div class="flex items-start justify-between gap-6">
          <div class="min-w-0 space-y-1">
            <span class="block text-sm font-medium text-foreground">启用上下文 Token 上限</span>
            <span class="block text-xs leading-relaxed text-muted-foreground">
              默认关闭（不设上限），直接交由所选模型的原生上下文窗口决定；开启后将自动裁剪较早历史消息并在超限时保护拦截。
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
    </template>
  </Tabs>
</template>
