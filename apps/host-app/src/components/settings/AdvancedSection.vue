<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { ArkAccordion } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { ChevronDown, Repeat2, RotateCcw, Terminal } from 'lucide-vue-next'
import {
  AGENT_LIMITS_BOUNDS,
  DEFAULT_AGENT_LIMITS,
  DEFAULT_SHELL_LIMITS,
  SHELL_LIMITS_BOUNDS,
  type ShellLimits,
} from '@agent/platform'
import { useAppSettings } from '../../composables/useAppSettings'

type NumericKey = 'defaultTimeoutSeconds' | 'maxTimeoutSeconds' | 'maxOutputChars'

interface LimitField {
  key: NumericKey
  label: string
  hint: string
  unit: string
  min: number
  max: number
  step: number
}

const { t } = useI18n()
const { settings, saving, error, available, load, update } = useAppSettings()

onMounted(load)

const fields = computed<LimitField[]>(() => [
  {
    key: 'defaultTimeoutSeconds',
    label: t('settings.advanced.shell.defaultTimeout'),
    hint: t('settings.advanced.shell.defaultTimeoutHint'),
    unit: t('settings.advanced.shell.seconds'),
    step: 5,
    ...SHELL_LIMITS_BOUNDS.defaultTimeoutSeconds,
  },
  {
    key: 'maxTimeoutSeconds',
    label: t('settings.advanced.shell.maxTimeout'),
    hint: t('settings.advanced.shell.maxTimeoutHint'),
    unit: t('settings.advanced.shell.seconds'),
    step: 5,
    ...SHELL_LIMITS_BOUNDS.maxTimeoutSeconds,
  },
  {
    key: 'maxOutputChars',
    label: t('settings.advanced.shell.maxOutput'),
    hint: t('settings.advanced.shell.maxOutputHint'),
    unit: t('settings.advanced.shell.chars'),
    step: 1_000,
    ...SHELL_LIMITS_BOUNDS.maxOutputChars,
  },
])

const maxRounds = computed(() => settings.value.agent.maxRounds)

const itemTrigger =
  'group flex w-full cursor-pointer items-center gap-2 px-4 py-3 text-sm font-medium text-foreground outline-none transition-colors hover:bg-accent/50'
const chevron = 'size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180'

/**
 * clamp 后可能与旧值相同，此时 vnode 的 value 没变，Vue 不会写回 DOM，
 * 所以提交后自己同步一次输入框。
 */
async function commitNumber(event: Event, read: () => number, write: (value: number) => Promise<void>) {
  const input = event.target as HTMLInputElement
  const parsed = input.value.trim() === '' ? Number.NaN : Number(input.value)

  if (Number.isFinite(parsed)) await write(parsed)
  input.value = String(read())
}

function commitShell(key: NumericKey, event: Event) {
  void commitNumber(
    event,
    () => settings.value.shell[key],
    (value) => update({ shell: { ...settings.value.shell, [key]: value } as ShellLimits })
  )
}

function commitRounds(event: Event) {
  void commitNumber(
    event,
    () => maxRounds.value,
    (value) => update({ agent: { maxRounds: value } })
  )
}
</script>

<template>
  <div class="space-y-5 px-6 py-5">
    <p class="text-xs leading-relaxed text-muted-foreground">{{ t('settings.advanced.description') }}</p>

    <ArkAccordion.Root v-if="available" multiple :default-value="['agent']" class="space-y-2">
      <ArkAccordion.Item value="agent" class="overflow-hidden rounded-xl border border-border bg-background">
        <ArkAccordion.ItemTrigger :class="itemTrigger">
          <Repeat2 class="size-4 shrink-0 text-muted-foreground" />
          <span class="flex-1 text-left">{{ t('settings.advanced.agent.title') }}</span>
          <ChevronDown :class="chevron" />
        </ArkAccordion.ItemTrigger>

        <ArkAccordion.ItemContent>
          <div class="space-y-4 border-t border-border px-4 py-4">
            <p class="text-xs leading-relaxed text-muted-foreground">
              {{ t('settings.advanced.agent.description') }}
            </p>

            <label class="flex items-start justify-between gap-6">
              <span class="min-w-0 space-y-1">
                <span class="block text-sm text-foreground">{{ t('settings.advanced.agent.maxRounds') }}</span>
                <span class="block text-xs leading-relaxed text-muted-foreground">
                  {{ t('settings.advanced.agent.maxRoundsHint') }}
                </span>
              </span>
              <span class="flex shrink-0 items-center gap-1.5 pt-0.5">
                <input
                  type="number"
                  inputmode="numeric"
                  :min="AGENT_LIMITS_BOUNDS.maxRounds.min"
                  :max="AGENT_LIMITS_BOUNDS.maxRounds.max"
                  step="1"
                  :value="maxRounds"
                  class="h-8 w-24 rounded-md border border-border bg-card px-2 text-right text-sm tabular-nums text-foreground outline-none transition-colors focus:border-primary"
                  @change="commitRounds"
                />
                <span class="w-8 text-xs text-muted-foreground">{{ t('settings.advanced.agent.rounds') }}</span>
              </span>
            </label>

            <div class="flex items-center justify-between gap-3 pt-1">
              <span v-if="saving" class="text-xs text-muted-foreground">{{ t('settings.advanced.saving') }}</span>
              <span v-else-if="error" class="min-w-0 truncate text-xs text-destructive">{{ error }}</span>
              <span v-else class="min-w-0" />

              <button
                type="button"
                class="flex shrink-0 cursor-pointer items-center gap-1.5 rounded-md px-2 py-1 text-xs text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
                @click="update({ agent: DEFAULT_AGENT_LIMITS })"
              >
                <RotateCcw class="size-3.5" />
                {{ t('settings.advanced.reset') }}
              </button>
            </div>
          </div>
        </ArkAccordion.ItemContent>
      </ArkAccordion.Item>

      <ArkAccordion.Item value="shell" class="overflow-hidden rounded-xl border border-border bg-background">
        <ArkAccordion.ItemTrigger :class="itemTrigger">
          <Terminal class="size-4 shrink-0 text-muted-foreground" />
          <span class="flex-1 text-left">{{ t('settings.advanced.shell.title') }}</span>
          <ChevronDown :class="chevron" />
        </ArkAccordion.ItemTrigger>

        <ArkAccordion.ItemContent>
          <div class="space-y-4 border-t border-border px-4 py-4">
            <p class="text-xs leading-relaxed text-muted-foreground">
              {{ t('settings.advanced.shell.description') }}
            </p>

            <label v-for="field in fields" :key="field.key" class="flex items-start justify-between gap-6">
              <span class="min-w-0 space-y-1">
                <span class="block text-sm text-foreground">{{ field.label }}</span>
                <span class="block text-xs leading-relaxed text-muted-foreground">{{ field.hint }}</span>
              </span>
              <span class="flex shrink-0 items-center gap-1.5 pt-0.5">
                <input
                  type="number"
                  inputmode="numeric"
                  :min="field.min"
                  :max="field.max"
                  :step="field.step"
                  :value="settings.shell[field.key]"
                  class="h-8 w-24 rounded-md border border-border bg-card px-2 text-right text-sm tabular-nums text-foreground outline-none transition-colors focus:border-primary"
                  @change="commitShell(field.key, $event)"
                />
                <span class="w-8 text-xs text-muted-foreground">{{ field.unit }}</span>
              </span>
            </label>

            <div class="flex items-center justify-between gap-3 pt-1">
              <span v-if="saving" class="text-xs text-muted-foreground">{{ t('settings.advanced.saving') }}</span>
              <span v-else-if="error" class="min-w-0 truncate text-xs text-destructive">{{ error }}</span>
              <span v-else class="min-w-0" />

              <button
                type="button"
                class="flex shrink-0 cursor-pointer items-center gap-1.5 rounded-md px-2 py-1 text-xs text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
                @click="update({ shell: DEFAULT_SHELL_LIMITS })"
              >
                <RotateCcw class="size-3.5" />
                {{ t('settings.advanced.reset') }}
              </button>
            </div>
          </div>
        </ArkAccordion.ItemContent>
      </ArkAccordion.Item>
    </ArkAccordion.Root>

    <p
      v-else
      class="rounded-xl border border-dashed border-border px-4 py-3 text-xs leading-relaxed text-muted-foreground"
    >
      {{ t('settings.advanced.shell.desktopOnly') }}
    </p>
  </div>
</template>
