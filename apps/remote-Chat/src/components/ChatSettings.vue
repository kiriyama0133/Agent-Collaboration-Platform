<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { Cpu, Globe, RotateCcw, Search } from 'lucide-vue-next'
import { getApiBaseUrl, setApiBaseUrl } from '@agent/api-client'
import { Button, Tabs, toaster, type TabItem } from '@agent/design-system'
import { DEFAULT_SERVER_CONFIG, type SettingsBridge } from '@agent/platform'
import ModelSection from './settings/ModelSection.vue'
import SearchSection from './settings/SearchSection.vue'

const subTab = ref<'server' | 'model' | 'search'>('server')
const subTabItems: TabItem[] = [
  { value: 'server', label: '服务地址', icon: Globe },
  { value: 'model', label: '模型配置', icon: Cpu },
  { value: 'search', label: '搜索配置', icon: Search },
]

const serverUrl = ref('')
const saving = ref(false)
const currentEffective = ref(getApiBaseUrl())

function getSettingsBridge(): SettingsBridge | undefined {
  if (typeof window === 'undefined') return undefined
  return (window as { agentBridge?: { settings?: SettingsBridge } }).agentBridge?.settings
}

onMounted(async () => {
  const bridge = getSettingsBridge()
  if (bridge) {
    try {
      const all = await bridge.get()
      serverUrl.value = all.server?.serverUrl ?? ''
      setApiBaseUrl(serverUrl.value)
    } catch {
      // 忽略首次读取失败
    }
  }
  currentEffective.value = getApiBaseUrl()
})

async function save() {
  saving.value = true
  try {
    const trimmed = serverUrl.value.trim().replace(/\/+$/, '')
    const bridge = getSettingsBridge()
    if (bridge) {
      const updated = await bridge.update({ server: { serverUrl: trimmed } })
      serverUrl.value = updated.server?.serverUrl ?? trimmed
    }
    setApiBaseUrl(serverUrl.value)
    currentEffective.value = getApiBaseUrl()
    toaster.success({
      title: '已更新 MafService 服务地址',
      description: currentEffective.value || '已恢复默认同源地址',
    })
  } finally {
    saving.value = false
  }
}

async function reset() {
  serverUrl.value = DEFAULT_SERVER_CONFIG.serverUrl
  await save()
}
</script>

<template>
  <Tabs v-model="subTab" :items="subTabItems" list-class="px-6 pt-2">
    <template #server>
      <div class="space-y-4 p-6">
        <div>
          <h3 class="text-sm font-semibold text-foreground">MafService 后端服务地址</h3>
          <p class="mt-1 text-xs leading-relaxed text-muted-foreground">
            由 Chat 微应用注册的服务连接配置。当前生效地址：
            <code class="rounded bg-muted px-1.5 py-0.5 font-mono text-[11px] text-foreground">
              {{ currentEffective || '(同源反代)' }}
            </code>
          </p>
        </div>

        <div class="flex items-center gap-2">
          <input
            v-model="serverUrl"
            type="url"
            placeholder="http://localhost:15100"
            class="min-w-0 flex-1 rounded-lg border border-border bg-background px-3 py-1.5 font-mono text-xs text-foreground outline-none focus:border-primary"
            @keydown.enter="void save()"
          />
          <Button size="sm" :disabled="saving" @click="void save()">保存</Button>
          <Button
            v-if="serverUrl"
            size="sm"
            variant="ghost"
            :disabled="saving"
            title="恢复默认"
            @click="void reset()"
          >
            <RotateCcw class="size-3.5" />
          </Button>
        </div>
      </div>
    </template>

    <template #model>
      <ModelSection v-if="subTab === 'model'" />
    </template>

    <template #search>
      <SearchSection v-if="subTab === 'search'" />
    </template>
  </Tabs>
</template>
