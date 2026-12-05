<script setup lang="ts">
import { useRemoteHost } from '@kiriyama-agent/remote-sdk'
import { useSampleStore } from './store'

const host = useRemoteHost()
const store = useSampleStore()

function jumpToApp() {
  void host?.navigate('remote-sample', { from: 'status-bar' })
}
</script>

<template>
  <button
    type="button"
    class="inline-flex cursor-pointer items-center gap-1.5 rounded px-1.5 py-0.5 text-[11px] text-foreground/80 transition-colors hover:bg-accent hover:text-accent-foreground"
    title="点击切回示例扩展应用"
    @click="jumpToApp"
  >
    <span class="size-1.5 rounded-full bg-emerald-500" />
    <span>Sample: {{ store.count }}</span>
  </button>
</template>
