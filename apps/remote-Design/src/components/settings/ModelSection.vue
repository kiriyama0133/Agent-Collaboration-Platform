<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { Button } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { Check, Eye, EyeOff, Loader2 } from 'lucide-vue-next'
import { useModelSettings } from '../../composables/useModelSettings'
import {
  MODEL_PROVIDERS,
  PROVIDERS_REQUIRING_ENDPOINT,
  type ModelProvider,
} from '../../constants/modelProviders'
import ProviderLogo from './ProviderLogo.vue'

const { t } = useI18n()
const {
  providerId,
  endpoint,
  modelId,
  apiKey,
  loading,
  saving,
  canApply,
  current,
  keepsStoredKey,
  load,
  selectProvider,
  apply,
  disconnect,
} = useModelSettings()

const showApiKey = ref(false)

const labelClass = 'text-sm font-medium text-foreground'
const hintClass = 'text-xs leading-relaxed text-muted-foreground'
const fieldClass =
  'h-9 w-full rounded-md border border-input bg-background px-3 text-sm text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25'

const needsEndpoint = computed(() => PROVIDERS_REQUIRING_ENDPOINT.has(providerId.value))

function providerLabel(item: ModelProvider): string {
  return item.id === 'custom' ? t('settings.model.custom') : item.name
}

function providerClass(selected: boolean) {
  return [
    'flex cursor-pointer items-center gap-2 rounded-lg border px-2.5 py-2 text-xs transition-colors',
    selected
      ? 'border-primary bg-accent text-accent-foreground'
      : 'border-border bg-background text-muted-foreground hover:bg-accent/50 hover:text-accent-foreground',
  ]
}

onMounted(load)
onUnmounted(disconnect)
</script>

<template>
  <div class="space-y-5 px-6 py-5">
    <section class="space-y-3">
      <div class="space-y-1">
        <p :class="labelClass">{{ t('settings.model.providerLabel') }}</p>
        <p :class="hintClass">{{ t('settings.model.providerDescription') }}</p>
      </div>

      <div
        class="grid grid-cols-2 gap-2 sm:grid-cols-3"
        role="radiogroup"
        :aria-label="t('settings.model.providerLabel')"
      >
        <button
          v-for="item in MODEL_PROVIDERS"
          :key="item.id"
          type="button"
          role="radio"
          :aria-checked="providerId === item.id"
          :class="providerClass(providerId === item.id)"
          @click="selectProvider(item.id)"
        >
          <span
            class="flex size-8 shrink-0 items-center justify-center rounded-lg bg-muted/60 text-foreground"
          >
            <ProviderLogo :icon="item.icon" :mono="item.mono" class="size-5" />
          </span>
          <span class="truncate">{{ providerLabel(item) }}</span>
          <Check v-if="providerId === item.id" class="ml-auto size-3.5 shrink-0" />
        </button>
      </div>
    </section>

    <section class="space-y-4 border-t border-border pt-5">
      <div class="space-y-1.5">
        <label for="design-model-endpoint" :class="labelClass">{{ t('settings.model.endpoint') }}</label>
        <input
          id="design-model-endpoint"
          v-model="endpoint"
          type="url"
          spellcheck="false"
          autocomplete="off"
          :class="fieldClass"
          :placeholder="t('settings.model.endpointPlaceholder')"
        />
        <p v-if="needsEndpoint" :class="hintClass">{{ t('settings.model.endpointHint') }}</p>
      </div>

      <div class="space-y-1.5">
        <label for="design-model-api-key" :class="labelClass">{{ t('settings.model.apiKey') }}</label>
        <div class="relative">
          <input
            id="design-model-api-key"
            v-model="apiKey"
            :type="showApiKey ? 'text' : 'password'"
            spellcheck="false"
            autocomplete="off"
            :class="[fieldClass, 'pr-9 font-mono']"
            :placeholder="keepsStoredKey ? '••••••••••••••••' : t('settings.model.apiKeyPlaceholder')"
          />
          <button
            type="button"
            class="absolute inset-y-0 right-0 flex w-9 cursor-pointer items-center justify-center text-muted-foreground transition-colors hover:text-foreground"
            :aria-label="t(showApiKey ? 'settings.model.hideApiKey' : 'settings.model.showApiKey')"
            @click="showApiKey = !showApiKey"
          >
            <EyeOff v-if="showApiKey" class="size-4" />
            <Eye v-else class="size-4" />
          </button>
        </div>
        <p :class="hintClass">
          {{ keepsStoredKey ? t('settings.model.apiKeyStored') : t('settings.model.apiKeyHint') }}
        </p>
      </div>

      <div class="space-y-1.5">
        <label for="design-model-id" :class="labelClass">{{ t('settings.model.modelId') }}</label>
        <input
          id="design-model-id"
          v-model="modelId"
          type="text"
          spellcheck="false"
          autocomplete="off"
          :class="[fieldClass, 'font-mono']"
          :placeholder="t('settings.model.modelIdPlaceholder')"
        />
      </div>

      <div class="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
        <p class="text-xs text-muted-foreground">
          <template v-if="current">
            <span class="text-foreground">{{ t('settings.model.current') }}</span>
            <span class="ml-1.5 font-mono">{{ current.endpoint }}</span>
            <span class="mx-1">·</span>
            <span class="font-mono">{{ current.modelId }}</span>
          </template>
          <template v-else>{{ t('settings.model.empty') }}</template>
        </p>

        <Button :disabled="!canApply || loading" @click="apply">
          <Loader2 v-if="saving" class="size-4 animate-spin" />
          {{ saving ? t('settings.model.applying') : t('settings.model.apply') }}
        </Button>
      </div>
    </section>
  </div>
</template>
