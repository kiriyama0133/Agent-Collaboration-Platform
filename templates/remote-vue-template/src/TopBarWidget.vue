<script setup lang="ts">
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { Badge, Button } from '@kiriyama-agent/remote-sdk/ui'
import { useSampleStore } from './store'

const host = useRemoteHost()
const store = useSampleStore()

function openAppSettings() {
  host?.openSettings('remote:remote-sample:sample')
}
</script>

<template>
  <div v-if="store.showTopDock" class="flex items-center gap-2">
    <Badge variant="secondary" class="text-[10px]">示例顶栏 · #{{ store.count }}</Badge>
    <Button size="sm" variant="ghost" class="h-6 px-2 text-xs" @click="store.increment()">
      +1
    </Button>
    <Button size="sm" variant="outline" class="h-6 px-2 text-xs" @click="openAppSettings">
      扩展设置
    </Button>
  </div>
</template>
