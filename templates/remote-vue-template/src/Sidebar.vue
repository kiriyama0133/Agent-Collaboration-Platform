<script setup lang="ts">
import { Button } from '@kiriyama-agent/remote-sdk/ui'
import { useSampleStore } from './store'

const store = useSampleStore()
</script>

<template>
  <div class="flex h-full flex-col gap-2 p-2 text-xs text-muted-foreground">
    <div class="font-medium text-foreground">示例侧栏插槽</div>
    <p>与主视图共享同一个隔离 Store 计数：{{ store.count }}</p>
    <Button size="sm" variant="outline" @click="store.increment()">侧栏 +1</Button>
  </div>
</template>
