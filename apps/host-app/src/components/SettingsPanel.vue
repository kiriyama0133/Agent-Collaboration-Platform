<script setup lang="ts">
import { computed } from 'vue'
import { ArkDialog, Tabs, type TabItem } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import { Cpu, Search, SlidersHorizontal, Wrench, X } from 'lucide-vue-next'
import PreferencesSection from './settings/PreferencesSection.vue'
import ModelSection from './settings/ModelSection.vue'
import SearchSection from './settings/SearchSection.vue'
import AdvancedSection from './settings/AdvancedSection.vue'

const open = defineModel<boolean>('open', { required: true })
const { t } = useI18n()

const activeTab = defineModel<string>('tab', { default: 'preferences' })

const tabItems = computed<TabItem[]>(() => [
  { value: 'preferences', label: t('settings.tabs.preferences'), icon: SlidersHorizontal },
  { value: 'model', label: t('settings.tabs.model'), icon: Cpu },
  { value: 'search', label: t('settings.tabs.search'), icon: Search },
  { value: 'advanced', label: t('settings.tabs.advanced'), icon: Wrench },
])
</script>

<template>
  <ArkDialog.Root v-model:open="open">
    <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
    <ArkDialog.Positioner class="fixed inset-0 z-50 flex items-center justify-center p-4">
      <ArkDialog.Content
        class="relative flex max-h-[min(90vh,680px)] w-[min(94vw,760px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground outline-none"
      >
        <div class="flex items-center justify-between gap-4 px-6 pt-5 pb-4">
          <ArkDialog.Title class="text-base font-medium text-foreground">
            {{ t('settings.title') }}
          </ArkDialog.Title>
          <ArkDialog.CloseTrigger
            class="flex size-8 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-accent-foreground"
          >
            <X class="size-4" />
          </ArkDialog.CloseTrigger>
        </div>

        <Tabs
          v-model="activeTab"
          :items="tabItems"
          class="min-h-0 flex-1"
          list-class="px-6"
          content-class="min-h-0 flex-1 overflow-y-auto"
        >
          <template #preferences>
            <PreferencesSection />
          </template>
          <template #model>
            <ModelSection />
          </template>
          <template #search>
            <SearchSection />
          </template>
          <template #advanced>
            <AdvancedSection />
          </template>
        </Tabs>
      </ArkDialog.Content>
    </ArkDialog.Positioner>
  </ArkDialog.Root>
</template>
