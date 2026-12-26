<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Cpu, Plug, SlidersHorizontal } from 'lucide-vue-next'
import { NumberInput, Switch, Tabs, toaster, type TabItem } from '@agent/design-system'
import { McpSettingsPanel } from '@kiriyama-agent/remote-sdk/ui'
import {
  DEFAULT_DESIGN_LIMITS,
  DESIGN_LIMITS_BOUNDS,
  loadDesignLimits,
  saveDesignLimits,
} from '../composables/useDesignLimits'
import { bindMafRuntime, getMafClient } from '../services/mafRuntime'
import ModelSection from './settings/ModelSection.vue'

bindMafRuntime()

const CONTEXT_PRESETS = [
  { label: '32K', value: 32_000 },
  { label: '64K', value: 64_000 },
  { label: '128K', value: 128_000 },
  { label: '200K', value: 200_000 },
  { label: '1M', value: 1_000_000 },
] as const

const subTab = ref<'model' | 'mcp' | 'limits'>('model')
const subTabItems: TabItem[] = [
  { value: 'model', label: '模型提供商', icon: Cpu },
  { value: 'mcp', label: 'MCP 工具', icon: Plug },
  { value: 'limits', label: '运行约束', icon: SlidersHorizontal },
]

const maxRounds = ref(DEFAULT_DESIGN_LIMITS.maxRounds)
const maxContextTokens = ref(DEFAULT_DESIGN_LIMITS.maxContextTokens)
const lastCustomTokens = ref<number>(DESIGN_LIMITS_BOUNDS.maxContextTokens.defaultEnabled)
const saving = ref(false)

const contextCapEnabled = computed(() => maxContextTokens.value > 0)

onMounted(() => {
  const limits = loadDesignLimits()
  maxRounds.value = limits.maxRounds
  maxContextTokens.value = limits.maxContextTokens
  if (limits.maxContextTokens > 0) lastCustomTokens.value = limits.maxContextTokens
})

async function commitRounds(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const updated = saveDesignLimits({ maxRounds: value, maxContextTokens: maxContextTokens.value })
    maxRounds.value = updated.maxRounds
    toaster.success({ title: `已更新 OpenPencil 单轮最大轮数为 ${maxRounds.value} 轮` })
  } finally {
    saving.value = false
  }
}

async function persistContextTokens(value: number) {
  if (!Number.isFinite(value)) return
  saving.value = true
  try {
    const updated = saveDesignLimits({ maxRounds: maxRounds.value, maxContextTokens: value })
    maxContextTokens.value = updated.maxContextTokens
    if (maxContextTokens.value > 0) {
      lastCustomTokens.value = maxContextTokens.value
      toaster.success({
        title: `已设置 OpenPencil 上下文 Token 上限为 ${maxContextTokens.value.toLocaleString()}`,
      })
    } else {
      toaster.success({ title: '已关闭 OpenPencil 本地上下文上限（交由模型原生上下文窗口决定）' })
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

    <template #limits>
      <div class="space-y-6 p-6">
        <label class="flex items-start justify-between gap-6">
          <span class="min-w-0 space-y-1">
            <span class="block text-sm font-medium text-foreground">单轮最大对话轮数</span>
            <span class="block text-xs leading-relaxed text-muted-foreground">
              OpenPencil 设计助手单次任务允许模型连续调用画布绘制、布局审计与预览工具的最大轮次（{{ DESIGN_LIMITS_BOUNDS.maxRounds.min }}–{{ DESIGN_LIMITS_BOUNDS.maxRounds.max }} 轮）。
            </span>
          </span>
          <span class="flex shrink-0 items-center gap-1.5 pt-0.5">
            <NumberInput
              :model-value="maxRounds"
              :min="DESIGN_LIMITS_BOUNDS.maxRounds.min"
              :max="DESIGN_LIMITS_BOUNDS.maxRounds.max"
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
                默认关闭（不设上限），直接交由模型的原生上下文窗口决定；开启后将自动按轮裁剪较早历史并在超限时拦截。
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
                  :min="DESIGN_LIMITS_BOUNDS.maxContextTokens.minEnabled"
                  :max="DESIGN_LIMITS_BOUNDS.maxContextTokens.max"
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
