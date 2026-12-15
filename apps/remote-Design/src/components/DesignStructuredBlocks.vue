<script setup lang="ts">
import { ref } from 'vue'
import { Check } from 'lucide-vue-next'
import type { PaletteSwatchItem, StylePresetOption } from '../services/designMentions'

const props = defineProps<{
  title?: string
  badge?: string
  swatches?: PaletteSwatchItem[]
  presets?: StylePresetOption[]
  disabled?: boolean
}>()

const emit = defineEmits<{
  selectPreset: [preset: StylePresetOption]
}>()

const copiedHex = ref<string | null>(null)
let copyResetTimer: ReturnType<typeof setTimeout> | undefined

async function copySwatchHex(hex: string) {
  try {
    await navigator.clipboard.writeText(hex)
    copiedHex.value = hex
    clearTimeout(copyResetTimer)
    copyResetTimer = setTimeout(() => {
      copiedHex.value = null
    }, 1200)
  } catch {
    // 剪贴板不可用时静默降级
  }
}
</script>

<template>
  <div class="flex flex-col gap-2.5 text-left">
    <!-- 推荐色板 / 提取色板摘要卡（内联色块，替代纯文本换行堆砌） -->
    <div
      v-if="props.swatches && props.swatches.length > 0"
      class="flex flex-col gap-2 rounded-xl border border-border bg-muted/35 p-3"
    >
      <div class="flex items-center justify-between gap-2">
        <span class="text-xs font-medium text-foreground">
          {{ props.title || '推荐色板' }}
        </span>
        <span v-if="props.badge" class="font-mono text-[11px] text-muted-foreground">
          {{ props.badge }}
        </span>
      </div>

      <div class="grid grid-cols-2 gap-1.5">
        <button
          v-for="swatch in props.swatches"
          :key="`${swatch.token ?? ''}-${swatch.hex}`"
          type="button"
          class="flex h-7 cursor-pointer items-center justify-between gap-1.5 rounded-md border border-border bg-card px-2 transition-colors hover:border-primary/50"
          :title="swatch.token ? `${swatch.token} · 点击复制 ${swatch.hex}` : `点击复制 ${swatch.hex}`"
          @click="copySwatchHex(swatch.hex)"
        >
          <div class="flex min-w-0 items-center gap-1.5">
            <span
              class="size-3 shrink-0 rounded-full border border-border/80"
              :style="{ backgroundColor: swatch.hex }"
            />
            <span class="truncate font-mono text-[11px] text-foreground">
              {{ swatch.hex.toUpperCase() }}
            </span>
          </div>
          <Check
            v-if="copiedHex === swatch.hex"
            class="size-3 shrink-0 text-primary"
          />
        </button>
      </div>
    </div>

    <slot />

    <!-- 可直接点击的 Skill 动作胶囊 -->
    <div v-if="props.presets && props.presets.length > 0" class="flex flex-col gap-1.5">
      <button
        v-for="preset in props.presets"
        :key="preset.key"
        type="button"
        :disabled="props.disabled"
        class="flex h-9 cursor-pointer items-center justify-between gap-2 rounded-md border px-3 text-left transition-colors disabled:pointer-events-none disabled:opacity-50"
        :class="
          preset.featured
            ? 'border-primary bg-accent/55 hover:bg-accent'
            : 'border-border bg-card hover:bg-muted/40'
        "
        @click="emit('selectPreset', preset)"
      >
        <span
          class="truncate font-mono text-xs font-medium"
          :class="preset.featured ? 'text-primary' : 'text-foreground'"
        >
          {{ preset.key }}
        </span>
        <span
          class="shrink-0 text-[11px] font-medium"
          :class="preset.featured ? 'text-primary' : 'text-muted-foreground'"
        >
          {{ preset.actionLabel }}
        </span>
      </button>
    </div>
  </div>
</template>
