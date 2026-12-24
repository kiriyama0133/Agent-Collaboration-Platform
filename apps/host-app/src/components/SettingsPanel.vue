<script setup lang="ts">
import { computed, ref, watch, type Component } from 'vue'
import { ArkDialog, Tabs, type TabItem } from '@agent/design-system'
import { useI18n } from '@agent/locales'
import type { RemoteHostContext } from '@kiriyama-agent/remote-sdk'
import { Puzzle, SlidersHorizontal, X } from 'lucide-vue-next'
import PreferencesSection from './settings/PreferencesSection.vue'
import RemoteBoundary from './RemoteBoundary.vue'
import RemoteHostProvider from './RemoteHostProvider.vue'

export interface HostSettingsExtensionTab {
  tabId: string
  appId: string
  label: string
  icon?: Component
  component: Component
  hostContext: RemoteHostContext
}

const props = withDefaults(
  defineProps<{
    extensions?: readonly HostSettingsExtensionTab[]
  }>(),
  {
    extensions: () => [],
  }
)

const open = defineModel<boolean>('open', { required: true })
const { t } = useI18n()

const activeTab = defineModel<string>('tab', { default: 'preferences' })
const hasOpened = ref(false)

/** 基座仅保留偏好设置；模型、搜索、数据库等业务配置由各微应用动态注册 */
const tabItems = computed<TabItem[]>(() => [
  { value: 'preferences', label: t('settings.tabs.preferences'), icon: SlidersHorizontal },
  ...props.extensions.map((ext) => ({
    value: ext.tabId,
    label: ext.label,
    icon: ext.icon ?? Puzzle,
  })),
])

watch(
  open,
  (isOpen) => {
    if (isOpen) {
      hasOpened.value = true
      if (!activeTab.value || !tabItems.value.some((item) => item.value === activeTab.value)) {
        activeTab.value = tabItems.value[0]?.value ?? 'preferences'
      }
    }
  },
  { immediate: true }
)

watch(tabItems, (items) => {
  if (!items.some((item) => item.value === activeTab.value)) {
    activeTab.value = items[0]?.value ?? 'preferences'
  }
})
</script>

<template>
  <ArkDialog.Root v-model:open="open" :lazy-mount="true" :unmount-on-exit="false">
    <ArkDialog.Backdrop class="fixed inset-0 z-40 bg-black/40" />
    <ArkDialog.Positioner
      class="fixed inset-0 z-50 flex items-center justify-center p-4 data-[state=closed]:pointer-events-none"
    >
      <ArkDialog.Content
        class="relative flex max-h-[min(90vh,680px)] w-[min(94vw,760px)] flex-col overflow-hidden rounded-2xl border border-border bg-card text-card-foreground outline-none data-[state=closed]:hidden"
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
          v-if="hasOpened"
          v-model="activeTab"
          default-value="preferences"
          :items="tabItems"
          class="min-h-0 flex-1"
          list-class="px-6"
          content-class="min-h-0 flex-1 overflow-y-auto"
        >
          <template #preferences>
            <PreferencesSection />
          </template>
          <template v-for="ext in props.extensions" :key="ext.tabId" #[ext.tabId]>
            <RemoteHostProvider :context="ext.hostContext">
              <RemoteBoundary :key="ext.tabId">
                <component :is="ext.component" />
              </RemoteBoundary>
            </RemoteHostProvider>
          </template>
        </Tabs>
      </ArkDialog.Content>
    </ArkDialog.Positioner>
  </ArkDialog.Root>
</template>
