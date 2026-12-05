<script setup lang="ts">
import { useRemoteHost, useSharedState } from '@kiriyama-agent/remote-sdk'
import { Badge, Button } from '@kiriyama-agent/remote-sdk/ui'
import { useSampleStore } from './store'

const host = useRemoteHost()
const shared = useSharedState()
const store = useSampleStore()

function pingHost() {
  store.increment()
  host?.setNavBadge(store.count)
  host?.notify({
    type: 'success',
    title: '来自扩展微应用的通知',
    description: `当前计数：${store.count}（主题：${shared.theme}）`,
  })
}
</script>

<template>
  <div class="flex h-full flex-col gap-4 bg-background p-6 text-foreground">
    <div class="flex items-center justify-between border-b border-border pb-4">
      <div>
        <h1 class="text-lg font-semibold">Sample Extension App v1.1.0</h1>
        <p class="text-xs text-muted-foreground">
          演示：侧栏插槽 · 顶部常驻 Dock 栏 · 底部常驻状态栏 · 全局设置页签 · 受控 IPC 私有存储
        </p>
      </div>
      <div class="flex items-center gap-2">
        <Badge variant="secondary">Theme: {{ shared.theme }}</Badge>
        <Badge variant="outline">IPC: {{ host?.ipc.isAvailable ? 'Desktop' : 'Web' }}</Badge>
      </div>
    </div>

    <div class="space-y-3 rounded-xl border border-border bg-card p-4">
      <p class="text-sm">{{ store.note }}</p>
      <div class="flex flex-wrap items-center gap-2">
        <Button size="sm" @click="pingHost">计数 +1（{{ store.count }}）并更新角标</Button>
        <Button variant="outline" size="sm" @click="host?.setNavBadge(null)">清除角标</Button>
        <Button
          variant="secondary"
          size="sm"
          @click="host?.openSettings('remote:remote-sample:sample')"
        >
          打开扩展设置页签
        </Button>
      </div>
    </div>
  </div>
</template>
