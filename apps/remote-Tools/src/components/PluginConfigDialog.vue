<script setup lang="ts">
import { reactive, ref, watch } from 'vue'
import { ArkDialog, Badge, Button, NumberInput } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { Wrench, X } from 'lucide-vue-next'
import type { BuiltinPluginEntry } from '../composables/useToolsCatalog'

const props = defineProps<{
  open: boolean
  builtinPlugin?: BuiltinPluginEntry
}>()

const emit = defineEmits<{
  'update:open': [value: boolean]
  saveBuiltin: [pluginId: string, config: Record<string, string | number | boolean>]
}>()

const { t } = useI18n()

const builtinValues = reactive<Record<string, string | number | boolean>>({})
const validationError = ref('')

function clearRecord(target: Record<string, unknown>) {
  for (const key of Object.keys(target)) {
    delete target[key]
  }
}

function resetForm() {
  validationError.value = ''
  clearRecord(builtinValues)
  if (props.builtinPlugin) {
    Object.assign(builtinValues, props.builtinPlugin.config)
  }
}

watch(
  () => [props.open, props.builtinPlugin] as const,
  ([isOpen]) => {
    if (isOpen) resetForm()
  },
  { immediate: true }
)

function handleSubmit() {
  validationError.value = ''
  if (!props.builtinPlugin) return

  const output: Record<string, string | number | boolean> = {}

  for (const field of props.builtinPlugin.manifest.config) {
    const raw = builtinValues[field.key]
    if (field.type === 'number') {
      const num = typeof raw === 'number' ? raw : Number(raw)
      if (field.required && !Number.isFinite(num)) {
        validationError.value = `${field.label} 必须为有效数字`
        return
      }
      output[field.key] = Number.isFinite(num) ? num : Number(field.defaultValue ?? 0)
    } else if (field.type === 'boolean') {
      output[field.key] = Boolean(raw)
    } else {
      const text = String(raw ?? '').trim()
      if (field.required && !text) {
        validationError.value = `${field.label} 不能为空`
        return
      }
      output[field.key] = text
    }
  }

  emit('saveBuiltin', props.builtinPlugin.manifest.id, output)
}
</script>

<template>
  <ArkDialog.Root
    :open="props.open"
    @update:open="(val: boolean) => emit('update:open', val)"
  >
    <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
    <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
      <ArkDialog.Content
        class="relative flex max-h-[min(88vh,640px)] w-[min(94vw,540px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground shadow-lg outline-none"
      >
        <div class="flex items-start justify-between gap-4 border-b border-border px-6 py-4">
          <div class="flex min-w-0 items-center gap-3">
            <div
              class="flex size-10 shrink-0 items-center justify-center overflow-hidden rounded-xl border border-border bg-muted/50"
            >
              <img
                v-if="props.builtinPlugin?.manifest.icon"
                :src="props.builtinPlugin.manifest.icon"
                :alt="props.builtinPlugin.manifest.name"
                class="size-6 object-contain"
              />
              <Wrench v-else class="size-5 text-primary" />
            </div>
            <div class="min-w-0">
              <ArkDialog.Title class="truncate text-base font-semibold text-foreground">
                {{ props.builtinPlugin?.manifest.name }}
              </ArkDialog.Title>
              <ArkDialog.Description class="mt-0.5 text-xs text-muted-foreground">
                {{ props.builtinPlugin?.manifest.description }}
              </ArkDialog.Description>
            </div>
          </div>

          <ArkDialog.CloseTrigger
            class="flex size-8 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
          >
            <X class="size-4" />
          </ArkDialog.CloseTrigger>
        </div>

        <form class="flex min-h-0 flex-1 flex-col" @submit.prevent="handleSubmit">
          <div v-if="props.builtinPlugin" class="min-h-0 flex-1 space-y-4 overflow-y-auto px-6 py-4">
            <div class="flex flex-wrap items-center gap-1.5 text-xs">
              <Badge variant="secondary">v{{ props.builtinPlugin.manifest.version }}</Badge>
              <Badge variant="outline">{{ props.builtinPlugin.manifest.runtime }}</Badge>
              <Badge v-if="props.builtinPlugin.manifest.author" variant="outline">
                {{ props.builtinPlugin.manifest.author }}
              </Badge>
            </div>

            <div
              v-for="field in props.builtinPlugin.manifest.config"
              :key="field.key"
              class="space-y-1.5"
            >
              <label class="text-xs font-medium text-foreground">
                {{ field.label }}
                <span v-if="field.required" class="text-destructive">*</span>
              </label>

              <label
                v-if="field.type === 'boolean'"
                class="flex cursor-pointer items-center gap-2 text-xs text-muted-foreground"
              >
                <input
                  v-model="builtinValues[field.key]"
                  type="checkbox"
                  class="size-4 rounded border-input accent-primary"
                />
                <span>{{ field.description ?? field.key }}</span>
              </label>

              <NumberInput
                v-else-if="field.type === 'number'"
                :model-value="typeof builtinValues[field.key] === 'number' ? (builtinValues[field.key] as number) : Number(builtinValues[field.key] ?? 0)"
                :step="field.key === 'quality' ? 0.05 : 1"
                class="w-full"
                input-class="h-9 bg-background text-left font-mono text-xs"
                @update:model-value="(val) => (builtinValues[field.key] = val)"
              />

              <input
                v-else
                v-model="builtinValues[field.key]"
                :type="field.type === 'secret' ? 'password' : 'text'"
                :placeholder="field.placeholder ?? ''"
                class="h-9 w-full rounded-lg border border-input bg-background px-3 font-mono text-xs outline-none focus:border-primary focus:ring-2 focus:ring-ring/30"
              />
            </div>

            <div v-if="props.builtinPlugin.manifest.uiExtensions.length > 0" class="space-y-1.5 pt-1">
              <span class="text-xs font-medium text-muted-foreground">
                UI Extensions ({{ props.builtinPlugin.manifest.uiExtensions.length }})
              </span>
              <div class="space-y-1.5">
                <div
                  v-for="ext in props.builtinPlugin.manifest.uiExtensions"
                  :key="ext.id"
                  class="flex items-center justify-between gap-2 rounded-lg border border-border bg-muted/30 px-3 py-2"
                >
                  <span class="font-mono text-xs font-semibold text-foreground">{{ ext.id }}</span>
                  <Badge variant="outline" class="font-mono text-[10px]">slot: {{ ext.slot }}</Badge>
                </div>
              </div>
            </div>

            <div v-if="props.builtinPlugin.manifest.tools.length > 0" class="space-y-1.5 pt-1">
              <span class="text-xs font-medium text-muted-foreground">
                Tools ({{ props.builtinPlugin.manifest.tools.length }})
              </span>
              <div class="space-y-1.5">
                <div
                  v-for="tool in props.builtinPlugin.manifest.tools"
                  :key="tool.name"
                  class="rounded-lg border border-border bg-muted/30 px-3 py-2"
                >
                  <div class="font-mono text-xs font-semibold text-foreground">{{ tool.name }}</div>
                  <p class="mt-0.5 text-[11px] leading-relaxed text-muted-foreground">{{ tool.description }}</p>
                </div>
              </div>
            </div>

            <p v-if="validationError" class="text-xs text-destructive">
              {{ validationError }}
            </p>
          </div>

          <div class="flex items-center justify-end gap-2 border-t border-border px-6 py-3">
            <Button type="button" variant="outline" size="sm" @click="emit('update:open', false)">
              {{ t('tools.actions.cancel') }}
            </Button>
            <Button type="submit" size="sm">
              {{ t('tools.actions.save') }}
            </Button>
          </div>
        </form>
      </ArkDialog.Content>
    </ArkDialog.Positioner>
  </ArkDialog.Root>
</template>
