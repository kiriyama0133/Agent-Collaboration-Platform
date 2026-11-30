<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import { Button } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { Check, Eye, EyeOff, Loader2 } from 'lucide-vue-next'
import { useSearchSettings } from '../../composables/useSearchSettings'
import { SEARCH_PROVIDERS, findSearchProvider } from '../../constants/searchProviders'
import ProviderLogo from './ProviderLogo.vue'

const { t } = useI18n()
const {
  providerId,
  provider,
  endpoint,
  maxResults,
  apiKey,
  saving,
  canApply,
  current,
  keepsStoredKey,
  load,
  selectProvider,
  apply,
  disconnect,
} = useSearchSettings()

const showApiKey = ref(false)

const labelClass = 'text-sm font-medium text-foreground'
const hintClass = 'text-xs leading-relaxed text-muted-foreground'
const fieldClass =
  'h-9 w-full rounded-md border border-input bg-background px-3 text-sm text-foreground outline-none transition-colors placeholder:text-muted-foreground/60 focus-visible:border-ring focus-visible:ring-2 focus-visible:ring-ring/25'

const currentProvider = computed(() => (current.value ? findSearchProvider(current.value.providerId) : null))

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
        <p :class="labelClass">{{ t('settings.search.providerLabel') }}</p>
        <p :class="hintClass">{{ t('settings.search.providerDescription') }}</p>
      </div>

      <div
        class="grid grid-cols-2 gap-2 sm:grid-cols-3"
        role="radiogroup"
        :aria-label="t('settings.search.providerLabel')"
      >
        <button
          v-for="item in SEARCH_PROVIDERS"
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
            <ProviderLogo :icon="item.icon" class="size-5" />
          </span>
          <span class="truncate">{{ item.name }}</span>
          <Check v-if="providerId === item.id" class="ml-auto size-3.5 shrink-0" />
        </button>
      </div>

      <p :class="hintClass">
        {{ t('settings.search.consoleHint') }}
        <a
          :href="provider.consoleUrl"
          target="_blank"
          rel="noreferrer"
          class="text-primary underline-offset-4 hover:underline"
        >
          {{ t('settings.search.consoleLink') }}
        </a>
      </p>
    </section>

    <section class="space-y-4 border-t border-border pt-5">
      <div class="space-y-1.5">
        <label for="search-endpoint" :class="labelClass">{{ t('settings.search.endpoint') }}</label>
        <input
          id="search-endpoint"
          v-model="endpoint"
          type="url"
          spellcheck="false"
          autocomplete="off"
          :class="fieldClass"
          :placeholder="provider.endpoint"
        />
        <p :class="hintClass">{{ t('settings.search.endpointHint') }}</p>
      </div>

      <div class="space-y-1.5">
        <label for="search-api-key" :class="labelClass">{{ t('settings.search.apiKey') }}</label>
        <div class="relative">
          <input
            id="search-api-key"
            v-model="apiKey"
            :type="showApiKey ? 'text' : 'password'"
            spellcheck="false"
            autocomplete="off"
            :class="[fieldClass, 'pr-9 font-mono']"
            :placeholder="t('settings.search.apiKeyPlaceholder')"
          />
          <button
            type="button"
            class="absolute inset-y-0 right-0 flex w-9 cursor-pointer items-center justify-center text-muted-foreground transition-colors hover:text-foreground"
            :aria-label="t(showApiKey ? 'settings.search.hideApiKey' : 'settings.search.showApiKey')"
            @click="showApiKey = !showApiKey"
          >
            <EyeOff v-if="showApiKey" class="size-4" />
            <Eye v-else class="size-4" />
          </button>
        </div>
        <p :class="hintClass">
          {{ keepsStoredKey ? t('settings.search.apiKeyStored') : t('settings.search.apiKeyHint') }}
        </p>
      </div>

      <div class="space-y-1.5">
        <label for="search-max-results" :class="labelClass">{{ t('settings.search.maxResults') }}</label>
        <input
          id="search-max-results"
          v-model.number="maxResults"
          type="number"
          min="1"
          max="50"
          :class="[fieldClass, 'font-mono']"
        />
        <p :class="hintClass">{{ t('settings.search.maxResultsHint') }}</p>
      </div>

      <div class="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
        <p class="text-xs text-muted-foreground">
          <template v-if="current?.hasApiKey">
            <span class="text-foreground">{{ t('settings.search.current') }}</span>
            <span class="ml-1.5">{{ currentProvider?.name }}</span>
            <span class="mx-1">·</span>
            <span class="font-mono">{{ current.maxResults }}</span>
          </template>
          <template v-else>{{ t('settings.search.empty') }}</template>
        </p>

        <Button :disabled="!canApply" @click="apply">
          <Loader2 v-if="saving" class="size-4 animate-spin" />
          {{ saving ? t('settings.search.applying') : t('settings.search.apply') }}
        </Button>
      </div>
    </section>
  </div>
</template>
