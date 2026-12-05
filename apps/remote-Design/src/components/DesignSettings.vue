<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { RotateCcw } from 'lucide-vue-next'
import { getApiBaseUrl, setApiBaseUrl } from '@agent/api-client'
import { Button, toaster } from '@agent/design-system'
import { DEFAULT_SERVER_CONFIG, type SettingsBridge } from '@agent/platform'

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
      title: '已更新 OpenPencil 后端服务地址',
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
  <div class="space-y-4 p-6">
    <div>
      <h3 class="text-sm font-semibold text-foreground">OpenPencil / MafService 后端服务地址</h3>
      <p class="mt-1 text-xs leading-relaxed text-muted-foreground">
        由 OpenPencil 微应用注册的服务连接配置（用于 AI 设计助手对话）。当前生效地址：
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
